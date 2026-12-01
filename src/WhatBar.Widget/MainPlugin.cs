using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using WidBar.SDK;
using WhatBar.Core.Data;
using WhatBar.Core.Diagnostics;
using WhatBar.Core.Models;
using WhatBar.Core.Pins;
using WhatBar.Core.Settings;
using WhatBar.Widget.Notifications;
using WhatBar.Widget.UI;

namespace WhatBar.Widget;

/// <summary>
/// The WidBar widget entry point. It owns one summary source, the persisted
/// presentation preferences and two native surfaces: a compact taskbar preview
/// and the conversation flyout. Filtering lives in <see cref="SummaryPolicy"/>,
/// not in the bridge transport. The only outbound actions are the user-clicked
/// exact-chat request and the explicit message-toast ownership lease.
/// </summary>
public sealed class MainPlugin :
    WidgetPluginBase,
    IWidgetFlyoutLifecycle,
    IConfigurableWidgetPlugin
{
    private static bool NativeMessageToastsGate => NotificationFeatureGate.Enabled;
    private static bool SyntheticToastContent => NotificationFeatureGate.Enabled;

    private IWhatsAppSummarySource _source = null!;
    private readonly LatestSnapshotState _latest = new();
    private readonly ConversationOrderState _order = new();
    private WhatsAppPreviewView? _preview;
    private WhatsAppFlyoutView? _flyout;
    private Grid? _flyoutRoot;
#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
    private CallFlyoutView? _callView;
    private string? _autoOpenedCallKey;
    private bool _callAlertWasShown;
#endif
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
    private bool _callActionInFlight;
    private string? _callActionCallId;
#endif
    private WhatBarSettings _settings = WhatBarSettings.Default;
    private SettingsCommitTracker _settingsCommit = new(null);
    private DiagnosticLogStore? _diagnostics;
    private WhatsAppAvailability? _lastDiagnosticAvailability;
    private PinController? _pins;
    private bool _flyoutVisible;

    private string _instanceId = string.Empty;
    private ZapFastNotificationSource? _notificationSource;
    private NotificationCandidateTracker? _notificationTracker;
    private MessageToastPresenter? _toastPresenter;
    private string? _lastNotificationAccount;
    private bool _nativePresenterReady;
    private bool _notificationFailed;
    private bool _disposed;
    private readonly SemaphoreSlim _notificationGate = new(1, 1);
#if WHATBAR_M3E3_PROBE
    private ProbeCommandServer? _probeCommands;
#endif

#if WHATBAR_M4D_PROBE
    // Disposable host builds only. The ordinary production identity remains
    // com.ekin.whatbar and is never selected by this compile-time symbol.
    public override string Id => "com.ekin.whatbar.m4dprobe";
#else
    public override string Id => "com.ekin.whatbar";
#endif

    public override string Name => "WhatBar";

    public override int PreviewLogicalWidth => 50;

    public override int FlyoutWidth => 372;

    public override int FlyoutHeight => 480;

    public override async Task InitializeAsync(IWidgetContext context)
    {
        _settingsCommit = new SettingsCommitTracker(context.SettingsJson);
        _settings = _settingsCommit.Committed;
        _instanceId = context.InstanceId;
        _source = CreateSource();
        _pins = new PinController(new PinStore(context.DataDirectory));
        _pins.Changed += OnPinsChanged;
        _diagnostics = new DiagnosticLogStore(
            Path.Combine(context.DataDirectory, "diagnostics"));
        var diagnosticsState = await _diagnostics
            .SetCommittedEnabledAsync(_settingsCommit.Committed.EnableDiagnosticLogging)
            .ConfigureAwait(false);
        _diagnostics.Log(
            DiagnosticEvent.Start,
            diagnosticsState.Success
                ? DiagnosticOutcome.Ok
                : DiagnosticOutcome.Failed);
        await base.InitializeAsync(context);
        _latest.Update(_source.Current);
        _pins.Update(_source.Current.Account?.AccountId, _source.Current.Chats);
        _source.SnapshotChanged += OnSnapshotChanged;
        _source.Start();
        await ReconcileMessageNotificationsAsync();
#if WHATBAR_M3E3_PROBE
        _probeCommands = new ProbeCommandServer(
            ProbePaths.CommandPipe(_instanceId),
            HandleProbeCommandAsync);
        _probeCommands.Start();
#endif
    }

    public override UIElement? CreatePreviewContent()
    {
        var raw = _latest.Latest ?? _source.Current;
        _preview = new WhatsAppPreviewView(Project(raw), _settings);
        return _preview;
    }

    public override UIElement? CreateFlyoutContent()
    {
        // A created flyout is a fresh open: recompute the full sort.
        _order.Reset();
        var raw = _latest.Latest ?? _source.Current;
        var view = BuildView(raw, trackOrder: true);
        _flyout = new WhatsAppFlyoutView(
            _source,
            view.Projected,
            _settings,
            view.Shortcuts,
            _pins!);
        _flyoutRoot = new Grid();
        _flyoutRoot.Children.Add(_flyout);
#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
        _callView = new CallFlyoutView();
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
        _callView.ActionRequested += OnCallActionRequested;
#endif
        _flyoutRoot.Children.Add(_callView);
        ApplyCall(raw, allowOpen: false);
#endif
        return _flyoutRoot;
    }

    public UIElement? CreateSettingsContent(IWidgetSettingsContext context)
    {
        return new WhatBarSettingsView(
            WhatBarSettings.FromJson(context.SettingsJson),
            context,
            _diagnostics,
            OnSettingsClosedFromView,
            _pins);
    }

    public override void OnSettingsDraftChanged(string settingsJson)
    {
        var observation = _settingsCommit.Observe(
            settingsJson,
            Context?.SettingsJson);

        // Drafts are previews. Only an observation equal to the host's
        // committed JSON is allowed to change persistent diagnostics.
        if (observation.IsCommitted)
        {
            ApplyCommittedSettings(observation);
        }

        var next = observation.Settings;
        if (next == _settings)
        {
            return;
        }

        _settings = next;
        ObserveNotificationSnapshot(_source.Current);
        _ = ReconcileMessageNotificationsAsync();
        var dispatcher = _flyout?.DispatcherQueue ?? _preview?.DispatcherQueue;
        if (dispatcher is not null && !dispatcher.HasThreadAccess)
        {
            dispatcher.TryEnqueue(ApplyLatest);
            return;
        }

        ApplyLatest();
    }

    private void OnSettingsClosedFromView()
    {
        if (_disposed)
        {
            return;
        }

        // IWidgetSettingsContext is the pending draft and still holds a
        // discarded value after Cancel. The plugin's Context.SettingsJson is
        // updated by the SDK only when Save commits, so it is the reliable
        // committed signal.
        var committedJson = Context?.SettingsJson ?? string.Empty;
        var observation = _settingsCommit.Observe(committedJson, committedJson);
        if (!observation.IsCommitted)
        {
            return;
        }

        ApplyCommittedSettings(observation);
        if (observation.Settings != _settings)
        {
            _settings = observation.Settings;
            ObserveNotificationSnapshot(_source.Current);
            _ = ReconcileMessageNotificationsAsync();
            ApplyLatest();
        }
    }

    private void ApplyCommittedSettings(SettingsCommitObservation observation)
    {
        if (observation.DiagnosticsChanged)
        {
            _ = ApplyDiagnosticStateAsync(observation.DiagnosticsEnabled);
        }

        if (_toastPresenter is not null)
        {
            _toastPresenter.PlaySound = observation.Settings.PlayNotificationSounds;
        }

        _diagnostics?.Log(DiagnosticEvent.SettingsCommitted, DiagnosticOutcome.Ok);
    }

    private async Task ApplyDiagnosticStateAsync(bool enabled)
    {
        var diagnostics = _diagnostics;
        if (diagnostics is null)
        {
            return;
        }

        var result = await diagnostics
            .SetCommittedEnabledAsync(enabled)
            .ConfigureAwait(false);
        if (!result.Success)
        {
            diagnostics.Log(DiagnosticEvent.Error, DiagnosticOutcome.Failed);
            return;
        }

        if (enabled)
        {
            diagnostics.Log(DiagnosticEvent.Start, DiagnosticOutcome.Ok);
        }
    }

    public void OnFlyoutShown()
    {
        _flyoutVisible = true;
        _order.Reset();
        _flyout?.ResetForOpen();
        ApplyLatest();
    }

    public void OnFlyoutHidden()
    {
        _flyoutVisible = false;
        _order.Reset();
#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
        _callView?.Reset();
        _callAlertWasShown = false;
#endif
        // Nothing polls or animates while hidden. The source still receives
        // summary events; only the badge needs them then.
    }

    public override async ValueTask DisposeAsync()
    {
        _notificationFailed = true;
        _disposed = true;
        if (_source is not null)
        {
            _source.SnapshotChanged -= OnSnapshotChanged;
        }
        if (_pins is not null)
        {
            _pins.Changed -= OnPinsChanged;
        }

#if WHATBAR_M3E3_PROBE
        var probeCommands = _probeCommands;
        _probeCommands = null;
        if (probeCommands is not null)
        {
            await probeCommands.DisposeAsync().ConfigureAwait(false);
        }
#endif

        await _notificationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopMessageNotificationsCoreAsync().ConfigureAwait(false);

            var presenter = _toastPresenter;
            _toastPresenter = null;
            if (presenter is not null)
            {
                presenter.Failed -= OnPresenterFailedEvent;
                await presenter.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _notificationGate.Release();
            _notificationGate.Dispose();
        }

        if (!string.IsNullOrWhiteSpace(_instanceId))
        {
            NativeNotificationRouter.UnregisterInstance(_instanceId);
        }

        var diagnostics = _diagnostics;
        _diagnostics = null;
        if (diagnostics is not null)
        {
            await diagnostics.DisposeAsync().ConfigureAwait(false);
        }

        if (_source is not null)
        {
            await _source.DisposeAsync();
        }

        _preview = null;
        _flyout = null;
        _flyoutRoot = null;
#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
        _callView = null;
#endif
        _pins = null;
    }

    private WhatsAppSnapshot Project(WhatsAppSnapshot snapshot) =>
        BuildView(snapshot, trackOrder: false).Projected;

    private (WhatsAppSnapshot Projected, IReadOnlyList<ChatSummary> Shortcuts) BuildView(
        WhatsAppSnapshot snapshot,
        bool trackOrder)
    {
        // One pin list per snapshot keeps the unread rows and the read
        // shortcuts consistent even if a mutation lands between the calls.
        var pins = PinsFor(snapshot);
        var previousOrder = trackOrder
            ? _order.PreviousOrder(snapshot, _settings, pins)
            : null;
        var projected = SummaryPolicy.Project(snapshot, _settings, pins, previousOrder);
        if (trackOrder)
        {
            _order.Remember(snapshot, _settings, pins, projected.Chats);
        }

        return (
            projected,
            SummaryPolicy.ReadShortcuts(snapshot, _settings, pins));
    }

    // The pins a snapshot may use are the ones stored for its own account.
    // After an account transition the newest frame and the pin store agree;
    // a frame still held by the UI does not borrow another account's order.
    private IReadOnlyList<string> PinsFor(WhatsAppSnapshot snapshot) =>
        _pins?.OrderedChatIdsFor(snapshot) ?? Array.Empty<string>();

    private void ApplyLatest() => Apply(_latest.Latest ?? _source.Current);

    private void OnPinsChanged(object? sender, EventArgs e)
    {
        ObserveNotificationSnapshot(_source.Current);
        ApplyLatest();
    }

    private void OnSnapshotChanged(object? sender, WhatsAppSnapshot snapshot)
    {
        // Publish the newest authoritative state before the UI callback runs.
        // A queued callback applies this latest value, not its captured frame.
        _latest.Update(snapshot);
        _pins?.Update(snapshot.Account?.AccountId, snapshot.Chats);
        if (_lastDiagnosticAvailability != snapshot.Availability)
        {
            _lastDiagnosticAvailability = snapshot.Availability;
            _diagnostics?.Log(
                snapshot.Availability switch
                {
                    WhatsAppAvailability.Connected => DiagnosticEvent.BridgeConnected,
                    WhatsAppAvailability.Reconnecting => DiagnosticEvent.BridgeReconnecting,
                    WhatsAppAvailability.Locked => DiagnosticEvent.BridgeLocked,
                    _ => DiagnosticEvent.BridgeDisconnected,
                },
                DiagnosticOutcome.Ok);
        }
        ObserveNotificationSnapshot(snapshot);
        var dispatcher = _flyout?.DispatcherQueue ?? _preview?.DispatcherQueue;
        if (dispatcher is not null && !dispatcher.HasThreadAccess)
        {
            dispatcher.TryEnqueue(ApplyLatest);
            return;
        }

        ApplyLatest();
    }

    private void ObserveNotificationSnapshot(WhatsAppSnapshot snapshot)
    {
        var tracker = _notificationTracker;
        if (tracker is null)
        {
            return;
        }

        var account = snapshot.Account?.AccountId;
        var accountChanged = !string.Equals(
            _lastNotificationAccount,
            account,
            StringComparison.Ordinal);
        _lastNotificationAccount = account;

        _ = tracker.ObserveSnapshot(
            snapshot,
            NotificationSettings,
            chatId => FilterFor(snapshot, chatId));

        if (!MessageNotificationsReady
            || snapshot.Availability != WhatsAppAvailability.Connected
            || accountChanged)
        {
            var presenter = _toastPresenter;
            if (presenter is not null)
            {
                _ = presenter.RetractAllAsync();
            }
        }

        if (_toastPresenter is { IsReady: false })
        {
            OnPresenterFailed("Windows message notifications became unavailable.");
        }
    }

    private void Apply(WhatsAppSnapshot snapshot)
    {
        // Only an open flyout keeps its established row order and scroll. The
        // preview and hidden surfaces always see the full current sort.
        var view = BuildView(snapshot, trackOrder: _flyoutVisible);
        _preview?.Apply(view.Projected, _settings);
        _flyout?.Apply(view.Projected, _settings, view.Shortcuts);
#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
        ApplyCall(snapshot, allowOpen: true);
#endif
    }

#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE
    /// <summary>
    /// Presents the read-only call mode and asks WidBar to open the flyout
    /// automatically for a new ringing call. The host has no plugin-facing
    /// close API, so this method never claims to dismiss the flyout itself.
    /// This experimental shared-flyout presentation is development-gated; it
    /// must not replace the ordinary conversation flyout in an ordinary build.
    /// </summary>
    private void ApplyCall(WhatsAppSnapshot snapshot, bool allowOpen)
    {
        if (!_settings.ShowIncomingCallAlerts)
        {
            _callView?.Reset();
            _callAlertWasShown = false;
            SetConversationVisible(true);
            return;
        }

        var call = CallPolicy.Project(snapshot, _settings);
        if (call is null)
        {
            if (_callView is null)
            {
                return;
            }

            if (_callView.IsOpen && _callAlertWasShown)
            {
                _callView.ShowUnavailable();
                SetConversationVisible(false);
            }
            else
            {
                _callView.Reset();
                SetConversationVisible(true);
            }

            return;
        }

        _callAlertWasShown = true;
        _callView?.Apply(snapshot, call);
        SetConversationVisible(false);

        if (allowOpen
            && CallPolicy.ShouldAutoOpen(
                snapshot,
                call,
                _autoOpenedCallKey,
                out var callKey))
        {
            _autoOpenedCallKey = callKey;
            Context?.RequestOpenFlyout();
        }
    }

    private void SetConversationVisible(bool visible)
    {
        if (_flyout is null)
        {
            return;
        }

        _flyout.Visibility = visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

#if WHATBAR_M4C_CALL_ACTIONS_PROBE
    private async void OnCallActionRequested(object? sender, bool answer)
    {
        if (_callActionInFlight)
        {
            return;
        }

        var snapshot = _latest.Latest ?? _source.Current;
        var call = CallPolicy.Project(snapshot, _settings);
        if (call is not { State: CallState.Ringing, Incoming: true }
            || string.IsNullOrWhiteSpace(call.CallId)
            || string.IsNullOrWhiteSpace(call.ActionToken)
            || snapshot.Account is null)
        {
            _callView?.ShowActionOutcome(CallActionOutcome.Rejected);
            return;
        }

        if (string.Equals(_callActionCallId, call.CallId, StringComparison.Ordinal))
        {
            return;
        }

        // Revalidate against the newest snapshot immediately before sending.
        // The server validates again, and the worker checks the generation a
        // third time.
        var latestSnapshot = _latest.Latest ?? _source.Current;
        var latestCall = CallPolicy.Project(latestSnapshot, _settings);
        if (latestCall is not { State: CallState.Ringing, Incoming: true }
            || !string.Equals(latestCall.CallId, call.CallId, StringComparison.Ordinal)
            || !string.Equals(latestCall.ActionToken, call.ActionToken, StringComparison.Ordinal)
            || latestCall.Generation != call.Generation
            || !string.Equals(
                latestSnapshot.Account?.AccountId,
                snapshot.Account.AccountId,
                StringComparison.Ordinal))
        {
            _callView?.ShowActionOutcome(CallActionOutcome.Rejected);
            return;
        }

        _callActionInFlight = true;
        _callActionCallId = call.CallId;
        try
        {
            var client = new ZapFastCallActionClient(CallDiscoveryPath());
            var result = await client
                .SendAsync(
                    snapshot.Account.AccountId,
                    call.CallId,
                    call.ActionToken,
                    call.Generation,
                    answer)
                .ConfigureAwait(true);
            var current = CallPolicy.Project(_latest.Latest ?? _source.Current, _settings);
            if (current is { State: CallState.Ringing }
                && string.Equals(current.CallId, call.CallId, StringComparison.Ordinal))
            {
                _callView?.ShowActionOutcome(result.Outcome);
            }
        }
        catch (Exception)
        {
            // A client-side exception after the request may have started is
            // ambiguous; never present it as a definite rejection.
            var current = CallPolicy.Project(_latest.Latest ?? _source.Current, _settings);
            if (current is { State: CallState.Ringing }
                && string.Equals(current.CallId, call.CallId, StringComparison.Ordinal))
            {
                _callView?.ShowActionOutcome(CallActionOutcome.OutcomeUnknown);
            }
        }
        finally
        {
            _callActionInFlight = false;
        }
    }

    private string CallDiscoveryPath()
    {
#if WHATBAR_M3E3_PROBE
        return ProbePaths.BridgePath(_instanceId);
#else
        return DiscoveryOverride() ?? ZapFastSummarySource.DefaultDiscoveryPath;
#endif
    }
#endif
#endif

    private MessageNotificationSettings NotificationSettings => new()
    {
        Enabled = _settings.EnableWindowsMessageNotifications,
        NotifyMutedChats = _settings.NotifyForMutedChats,
    };

    private bool MessageNotificationsReady =>
        NativeMessageToastsGate
        && !_notificationFailed
        && _settings.EnableWindowsMessageNotifications
        && _nativePresenterReady
        && _toastPresenter is { IsReady: true }
        && _notificationTracker is not null;

    private NotificationFilter FilterFor(WhatsAppSnapshot snapshot, string chatId)
    {
        var pins = PinsFor(snapshot);
        var isPinned = pins.Any(id =>
            string.Equals(id, chatId, StringComparison.Ordinal));
        var whitelist = _settings.ChatWhitelist ?? ChatWhitelist.Empty;
        var excludedByWhitelist = whitelist.IsActive
            && !whitelist.Allows(snapshot.Account?.AccountId, chatId);
        return new NotificationFilter(
            _settings.ExcludeMuted,
            _settings.ExcludeArchived,
            _settings.CustomPinsOverrideFilters,
            isPinned,
            excludedByWhitelist);
    }

    private async Task ReconcileMessageNotificationsAsync()
    {
        await _notificationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            if (!NativeMessageToastsGate
                || !_settings.EnableWindowsMessageNotifications
                || _notificationFailed)
            {
                await StopMessageNotificationsCoreAsync().ConfigureAwait(false);
                return;
            }

            if (_toastPresenter is null)
            {
#if WHATBAR_M3E3_PROBE
                IMessageToastSink sink = new ProbeToastSink(_instanceId);
#else
                IMessageToastSink sink = new WindowsAppNotificationSink(
                    Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
#endif
                var presenter = new MessageToastPresenter(
                    sink,
                    _instanceId,
                    SyntheticToastContent,
                    _settingsCommit.Committed.PlayNotificationSounds);
                presenter.Failed += OnPresenterFailedEvent;
#if WHATBAR_M3E3_PROBE
                // The recording sink has no native activation; the probe
                // command pipe exercises the same activation route instead.
                const bool registered = true;
                string? registrationError = null;
#else
                var registered = NativeNotificationRouter.TryRegisterInstance(
                    _instanceId,
                    OnToastActivated,
                    out var registrationError);
#endif
                if (!registered || !presenter.IsReady)
                {
                    presenter.Failed -= OnPresenterFailedEvent;
                    await presenter.DisposeAsync().ConfigureAwait(false);
                    _nativePresenterReady = false;
                    _notificationFailed = true;
                    _ = registrationError;
                    await StopMessageNotificationsCoreAsync().ConfigureAwait(false);
                    return;
                }

                _toastPresenter = presenter;
            }

            _nativePresenterReady = _toastPresenter.IsReady;
            if (!_nativePresenterReady)
            {
                _notificationFailed = true;
                await StopMessageNotificationsCoreAsync().ConfigureAwait(false);
                return;
            }

            if (_notificationTracker is null)
            {
                var tracker = new NotificationCandidateTracker();
                tracker.CandidateAdded += OnCandidateAdded;
                tracker.CandidateRetracted += OnCandidateRetracted;
                _notificationTracker = tracker;
            }

            if (_notificationSource is null)
            {
#if WHATBAR_M3E3_PROBE
                var discoveryPath = ProbePaths.BridgePath(_instanceId);
#else
                var discoveryPath = DiscoveryOverride();
#endif
                var source = new ZapFastNotificationSource(
                    () => _source.Current,
                    discoveryPath);
                source.EventReceived += OnNotificationEvent;
                source.OwnershipChanged += OnNotificationOwnershipChanged;
                _notificationSource = source;
                source.Start(() => MessageNotificationsReady);
            }
        }
        finally
        {
            _notificationGate.Release();
        }
    }

    private async Task StopMessageNotificationsCoreAsync()
    {
        _nativePresenterReady = false;

        // Retire queued presentations and remove this instance's notifications
        // before waiting for the event source to release its lease.
        if (_toastPresenter is not null)
        {
            await _toastPresenter.RetractAllAsync().ConfigureAwait(false);
        }

        var source = _notificationSource;
        _notificationSource = null;
        if (source is not null)
        {
            source.EventReceived -= OnNotificationEvent;
            source.OwnershipChanged -= OnNotificationOwnershipChanged;
            await source.DisposeAsync().ConfigureAwait(false);
        }

        var tracker = _notificationTracker;
        _notificationTracker = null;
        if (tracker is not null)
        {
            tracker.CandidateAdded -= OnCandidateAdded;
            tracker.CandidateRetracted -= OnCandidateRetracted;
            tracker.Clear();
        }
    }

    private void OnNotificationEvent(object? sender, IncomingMessageEvent message)
    {
        var tracker = _notificationTracker;
        if (tracker is null || !MessageNotificationsReady)
        {
            return;
        }

        var snapshot = _source.Current;
        var result = tracker.Offer(
            message,
            snapshot,
            NotificationSettings,
            hostReady: true,
            FilterFor(snapshot, message.ChatId));
        if (!result.IsCandidate)
        {
            _diagnostics?.Log(
                DiagnosticEvent.MessageSuppressed,
                DiagnosticOutcome.Rejected);
        }
#if WHATBAR_M3E3_PROBE
        ProbeRecordEvent(message, snapshot, result);
#endif
    }

    private void OnNotificationOwnershipChanged(
        object? sender,
        NotificationOwnershipState state)
    {
#if WHATBAR_M3E3_PROBE
        ProbeRecordOwnership(state);
#endif
        _diagnostics?.Log(
            state.Owned
                ? DiagnosticEvent.OwnershipAcquired
                : DiagnosticEvent.OwnershipLost,
            state.Owned
                ? DiagnosticOutcome.Ok
                : DiagnosticOutcome.Unavailable);
        if (state.Owned || _toastPresenter is null)
        {
            return;
        }

        // ZapFast resumed its own message toasts. Retire this instance's
        // queued presentations and notifications; a later re-acquisition
        // starts under a new presenter epoch.
        _ = _toastPresenter.RetractAllAsync();
    }

    private void OnCandidateAdded(object? sender, MessageNotificationCandidate candidate)
    {
        var presenter = _toastPresenter;
        var tracker = _notificationTracker;
        if (presenter is null || tracker is null || !MessageNotificationsReady)
        {
            return;
        }

        var ticket = presenter.CaptureTicket(
            candidate.Message.AccountId,
            candidate.Message.ChatId,
            candidate.Message.Generation);
        _ = PresentCandidateAsync(candidate, presenter, tracker, ticket);
    }

    private async Task PresentCandidateAsync(
        MessageNotificationCandidate candidate,
        MessageToastPresenter presenter,
        NotificationCandidateTracker tracker,
        PresentationTicket ticket)
    {
        try
        {
            if (!MessageNotificationsReady)
            {
                return;
            }

            // A grouped chat replaces its pending candidate. A superseded
            // message must not create a second toast.
            var stillPending = tracker.Pending.Any(entry =>
                string.Equals(
                    entry.Message.AccountId,
                    candidate.Message.AccountId,
                    StringComparison.Ordinal)
                && string.Equals(
                    entry.Message.ChatId,
                    candidate.Message.ChatId,
                    StringComparison.Ordinal)
                && string.Equals(
                    entry.Message.MessageId,
                    candidate.Message.MessageId,
                    StringComparison.Ordinal));
            if (!stillPending)
            {
                return;
            }

            var snapshot = _source.Current;
            var filter = FilterFor(snapshot, candidate.Message.ChatId);
            if (MessageNotificationPolicy.CurrentSuppression(
                    candidate.Message,
                    snapshot,
                    NotificationSettings,
                    filter) != NotificationSuppressionReason.None)
            {
                return;
            }

            if (snapshot.Foreground
                && string.Equals(
                    snapshot.ForegroundChatId,
                    candidate.Message.ChatId,
                    StringComparison.Ordinal))
            {
                return;
            }

            if (!MessageNotificationsReady)
            {
                return;
            }

            var shown = await presenter.ShowAsync(candidate, ticket).ConfigureAwait(false);
            _diagnostics?.Log(
                shown
                    ? DiagnosticEvent.MessageShown
                    : DiagnosticEvent.MessageSuppressed,
                shown
                    ? DiagnosticOutcome.Ok
                    : DiagnosticOutcome.Rejected);
            if (!shown)
            {
                // A stale ticket or a superseded generation is a normal
                // retirement, not a presenter failure.
                if (!presenter.IsReady)
                {
                    OnPresenterFailed("The native message toast could not be submitted.");
                }
            }
        }
        catch (Exception)
        {
            OnPresenterFailed("The native message-toast presenter failed.");
        }
    }

    private void OnCandidateRetracted(object? sender, NotificationRetraction retraction)
    {
        var presenter = _toastPresenter;
        if (presenter is not null)
        {
            _ = presenter.RetractAsync(retraction);
        }
    }

    private void OnPresenterFailedEvent(object? sender, string reason) =>
        OnPresenterFailed(reason);

    private void OnPresenterFailed(string reason)
    {
        if (_disposed || _notificationFailed)
        {
            return;
        }

        _diagnostics?.Log(DiagnosticEvent.Error, DiagnosticOutcome.Failed);
        _notificationFailed = true;
        _nativePresenterReady = false;
        _ = Task.Run(async () =>
        {
            try
            {
                await _notificationGate.WaitAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                await StopMessageNotificationsCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _notificationGate.Release();
            }
        });
        _ = reason;
    }

    private void OnToastActivated(ToastActivation activation)
    {
        _ = RouteToastAsync(activation);
    }

    private async Task RouteToastAsync(ToastActivation activation)
    {
        try
        {
            var target = ToastNavigationPolicy.Resolve(
                _source.Current,
                activation.AccountId,
                activation.ChatId);
            if (target is null)
            {
                return;
            }

            await _source
                .OpenChatAsync(target.AccountId, target.ChatId, target.Generation)
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A toast click is best effort and never exposes stale identity.
        }
    }

    private static string? DiscoveryOverride()
    {
        var path = Environment.GetEnvironmentVariable("WHATBAR_BRIDGE_DISCOVERY");
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

#if WHATBAR_M3E3_PROBE
    private void ProbeRecordOwnership(NotificationOwnershipState state)
    {
        try
        {
            Directory.CreateDirectory(ProbePaths.JournalDirectory);
            File.AppendAllText(
                Path.Combine(
                    ProbePaths.JournalDirectory,
                    $"ownership-{ProbePaths.Safe(_instanceId)}.jsonl"),
                JsonSerializer.Serialize(new
                {
                    at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    owned = state.Owned,
                    account = state.AccountId,
                    generation = state.Generation,
                    reason = state.Reason,
                }) + "\n");
        }
        catch (Exception)
        {
        }
    }

    private void ProbeRecordEvent(
        IncomingMessageEvent message,
        WhatsAppSnapshot snapshot,
        NotificationEligibility result)
    {
        try
        {
            var chat = snapshot.Chats.FirstOrDefault(row =>
                string.Equals(row.ChatId, message.ChatId, StringComparison.Ordinal));
            Directory.CreateDirectory(ProbePaths.JournalDirectory);
            File.AppendAllText(
                Path.Combine(
                    ProbePaths.JournalDirectory,
                    $"events-{ProbePaths.Safe(_instanceId)}.jsonl"),
                JsonSerializer.Serialize(new
                {
                    at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    account = message.AccountId,
                    chat = message.ChatId,
                    message = message.MessageId,
                    generation = message.Generation,
                    candidate = result.IsCandidate,
                    reason = result.Reason.ToString(),
                    snapshot = new
                    {
                        availability = snapshot.Availability.ToString(),
                        account = snapshot.Account?.AccountId,
                        generation = snapshot.Generation,
                        chatUnread = chat?.UnreadCount,
                        chatMuted = chat?.Muted,
                        chatArchived = chat?.Archived,
                    },
                }) + "\n");
        }
        catch (Exception)
        {
        }
    }

    private async Task<string> HandleProbeCommandAsync(ProbeCommand command)
    {
        switch (command.Command)
        {
            case "click":
                if (string.IsNullOrWhiteSpace(command.Account)
                    || string.IsNullOrWhiteSpace(command.Chat))
                {
                    return "missing";
                }

                await RouteToastAsync(new ToastActivation(
                    _instanceId,
                    command.Account,
                    command.Chat)).ConfigureAwait(false);
                return "ok";

            case "cleanup":
                if (_toastPresenter is not null)
                {
                    await _toastPresenter.RetractAllAsync().ConfigureAwait(false);
                }

                return "ok";

            case "release":
                await _notificationGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await StopMessageNotificationsCoreAsync().ConfigureAwait(false);
                }
                finally
                {
                    _notificationGate.Release();
                }

                return "ok";

            case "settings":
                if (command.Settings is not null)
                {
                    OnSettingsDraftChanged(command.Settings);
                }

                return "ok";

            case "status":
                var ownership = _notificationSource?.Ownership;
                return JsonSerializer.Serialize(new
                {
                    owned = ownership?.Owned ?? false,
                    ready = MessageNotificationsReady,
                    pending = _notificationTracker?.Pending.Count ?? 0,
                    group = _toastPresenter?.Group,
                    reason = ownership?.Reason,
                    failed = _notificationFailed,
                    enabled = _settings.EnableWindowsMessageNotifications,
                    gate = NativeMessageToastsGate,
                    presenterReady = _nativePresenterReady,
                    presenterReason = _toastPresenter?.UnavailableReason,
                    hasPresenter = _toastPresenter is not null,
                    hasSource = _notificationSource is not null,
                    root = ProbePaths.Root,
                });

            default:
                return "unknown";
        }
    }
#endif

    private IWhatsAppSummarySource CreateSource()
    {
        var mode = Environment.GetEnvironmentVariable("WHATBAR_SOURCE");
        if (string.Equals(mode, "mock", StringComparison.OrdinalIgnoreCase))
        {
            return new MockWhatsAppSummarySource();
        }

#if WHATBAR_M3E3_PROBE
        return new ZapFastSummarySource(ProbePaths.BridgePath(_instanceId));
#else
        return new ZapFastSummarySource(DiscoveryOverride());
#endif
    }
}
