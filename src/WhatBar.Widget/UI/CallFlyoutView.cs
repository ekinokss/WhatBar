using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WhatBar.Core.Data;
using WhatBar.Core.Models;

namespace WhatBar.Widget.UI;

#if WHATBAR_M4D_CALL_PRESENTATION_PROBE || WHATBAR_M4C_CALL_ACTIONS_PROBE

/// <summary>
/// The call mode of the WidBar flyout. Production shows no actionable
/// controls. A separate compile-time probe may expose Answer/Decline for
/// synthetic verification only; ZapFast remains the call engine in both.
/// </summary>
public sealed class CallFlyoutView : Grid
{
    private readonly Border _card;
    private readonly TextBlock _title;
    private readonly TextBlock _status;
    private readonly TextBlock _note;
    private readonly Border _mark;
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
    private readonly Button _answer;
    private readonly Button _decline;
    private string? _actionCallId;
    private bool _actionSent;
    private bool _actionInFlight;
    private string? _actionMessage;
#endif

    public CallFlyoutView()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Padding = new Thickness(18);
        Background = new SolidColorBrush(Colors.Transparent);
        Visibility = Visibility.Collapsed;

        _mark = new Border
        {
            Width = 52,
            Height = 52,
            CornerRadius = new CornerRadius(26),
            Background = Ui.Solid(Ui.WhatsAppGreen),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = Ui.Icon("\uE8BD", 24, Ui.Solid(Colors.White)),
        };

        _title = Ui.Text(string.Empty, "WhatBarTitleText");
        _title.TextWrapping = TextWrapping.Wrap;
        _status = Ui.Text(string.Empty, "WhatBarSecondaryText");
        _status.TextWrapping = TextWrapping.Wrap;
        _note = Ui.Text(
            "Answer or decline in ZapFast. Call controls are not enabled in this preview.",
            "WhatBarCaptionText",
            wrap: true);
        AutomationProperties.SetLiveSetting(_title, AutomationLiveSetting.Assertive);

        var body = new StackPanel
        {
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
        };
        body.Children.Add(_mark);
        body.Children.Add(_title);
        body.Children.Add(_status);
        body.Children.Add(_note);
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
        var actions = BuildActions(out var answer, out var decline);
        _answer = answer;
        _decline = decline;
        body.Children.Add(actions);
#endif

        _card = new Border
        {
            Padding = new Thickness(20),
            CornerRadius = new CornerRadius(14),
            Background = Ui.Tinted(Ui.WhatsAppGreen, 24),
            BorderThickness = new Thickness(1),
            BorderBrush = Ui.Brush("DividerStrokeColorDefaultBrush"),
            Child = body,
        };
        Children.Add(_card);
    }

#if WHATBAR_M4C_CALL_ACTIONS_PROBE
    public event EventHandler<bool>? ActionRequested;

    private UIElement BuildActions(out Button answer, out Button decline)
    {
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 0),
        };
        answer = BuildButton("Answer", "Answer this synthetic call");
        decline = BuildButton("Decline", "Decline this synthetic call");
        answer.Visibility = Visibility.Collapsed;
        decline.Visibility = Visibility.Collapsed;
        answer.Click += (_, _) => RequestAction(answer: true);
        decline.Click += (_, _) => RequestAction(answer: false);
        actions.Children.Add(answer);
        actions.Children.Add(decline);
        return actions;
    }

    private static Button BuildButton(string text, string automationName)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 88,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(button, automationName);
        return button;
    }

    private void RequestAction(bool answer)
    {
        if (_actionSent || _actionInFlight)
        {
            return;
        }

        _actionInFlight = true;
        _answer.IsEnabled = false;
        _decline.IsEnabled = false;
        ActionRequested?.Invoke(this, answer);
    }

    /// <summary>
    /// Shows only the request outcome. The token is never displayed or logged;
    /// subsequent call state remains authoritative for success or failure.
    /// </summary>
    public void ShowActionOutcome(CallActionOutcome outcome)
    {
        _actionInFlight = false;
        _actionSent = true;
        _actionMessage = outcome switch
        {
            CallActionOutcome.Rejected =>
                "The action was rejected before dispatch. The call is unchanged.",
            CallActionOutcome.AcceptedForDispatch =>
                "Accepted for dispatch. Waiting for ZapFast call state.",
            _ =>
                "Outcome unknown. The request may have been dispatched; do not retry automatically.",
        };
        _note.Text = _actionMessage;
        _answer.IsEnabled = false;
        _decline.IsEnabled = false;
    }
#endif

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Apply(WhatsAppSnapshot snapshot, CallSummary? call)
    {
        if (call is null)
        {
            Reset();
            return;
        }

        _title.Text = CallPolicy.Title(snapshot, call);
        _status.Text = CallPolicy.Status(call);
        _mark.Background = Ui.Solid(
            call.State == CallState.Ended ? Ui.NeutralGray : Ui.WhatsAppGreen);
        Visibility = Visibility.Visible;
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
        if (!string.Equals(_actionCallId, call.CallId, StringComparison.Ordinal))
        {
            _actionCallId = call.CallId;
            _actionSent = false;
            _actionInFlight = false;
            _actionMessage = null;
        }

        var actionable = call.State == CallState.Ringing
            && call.Incoming
            && !string.IsNullOrWhiteSpace(call.ActionToken);
        _answer.Visibility = actionable ? Visibility.Visible : Visibility.Collapsed;
        _decline.Visibility = actionable ? Visibility.Visible : Visibility.Collapsed;
        var enabled = actionable && !_actionSent && !_actionInFlight;
        _answer.IsEnabled = enabled;
        _decline.IsEnabled = enabled;
        _note.Text = _actionMessage ?? (actionable
            ? "Choose Answer or Decline. ZapFast still owns the call."
            : call.State == CallState.Ended
                ? "The call has ended. ZapFast owns the call state; this alert cannot close automatically in this host."
                : "Answer or decline in ZapFast. No action capability is available.");
#else
        _note.Text = call.State == CallState.Ended
            ? "The call has ended. ZapFast owns the call state; this alert cannot close automatically in this host."
            : "Answer or decline in ZapFast. Call controls are not enabled in this preview.";
#endif
    }

    /// <summary>
    /// Keeps a generic, identity-free call card after a disconnect or a
    /// completed call instead of restoring the conversation flyout.
    /// </summary>
    public void ShowUnavailable()
    {
        _title.Text = "Call status unavailable";
        _status.Text = "ZapFast is no longer reporting an incoming call.";
        _note.Text = "The alert is kept until you close the flyout.";
        _mark.Background = Ui.Solid(Ui.NeutralGray);
        Visibility = Visibility.Visible;
#if WHATBAR_M4C_CALL_ACTIONS_PROBE
        _answer.Visibility = Visibility.Collapsed;
        _decline.Visibility = Visibility.Collapsed;
#endif
    }

    public void Reset() => Visibility = Visibility.Collapsed;
}
#endif
