using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;
using WhatBar.Installer;

namespace WhatBar.Installer.Gui;

/// <summary>
/// Consumer-facing backend setup. It selects the newest compatible public
/// release, checks prerequisites, explains the unsigned/provenance boundary,
/// and then runs the qualified update helper from the same release. The
/// engineering controls remain available under Advanced options.
/// </summary>
internal sealed class ConsumerSetupForm : Form
{
    private const string DotNetUri = "https://dotnet.microsoft.com/download/dotnet/10.0";
    private const string VcRuntimeUri = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";
    private const string PrivacyUri = "https://github.com/ekinokss/WhatBar/blob/main/docs/public/PRIVACY.md";
    private const string SupportUri = "https://github.com/ekinokss/WhatBar/issues";
    private const string LogPath = @"%LOCALAPPDATA%\WhatBar\setup.log";

    private static readonly Color WindowBack = Color.FromArgb(243, 246, 251);
    private static readonly Color Surface = Color.White;
    private static readonly Color SurfaceMuted = Color.FromArgb(248, 250, 252);
    private static readonly Color Brand = Color.FromArgb(15, 108, 189);
    private static readonly Color BrandDark = Color.FromArgb(11, 45, 79);
    private static readonly Color CardBorder = Color.FromArgb(221, 227, 236);
    private static readonly Color Ink = Color.FromArgb(17, 24, 39);
    private static readonly Color Muted = Color.FromArgb(100, 112, 130);
    private static readonly Color Good = Color.FromArgb(21, 128, 61);
    private static readonly Color Warn = Color.FromArgb(180, 83, 9);
    private static readonly Color Bad = Color.FromArgb(185, 28, 28);

    private static readonly string[] ProgressSteps =
    [
        "Check release",
        "Download & verify",
        "Back up profile",
        "Install ZapFast",
        "Start ZapFast",
    ];

    private readonly WindowsInstallerEnvironment _environment = new();
    private readonly Panel _body;
    private readonly TableLayoutPanel _cards;
    private readonly Panel _statusCard;
    private readonly Label _widBarStatus;
    private readonly Label _whatBarStatus;
    private readonly Label _zapFastStatus;
    private readonly Panel _actionCard;
    private readonly Label _actionTitle;
    private readonly Label _actionDetail;
    private readonly Button _primary;
    private readonly Panel _progressCard;
    private readonly ProgressBar _progress;
    private readonly Label _progressTitle;
    private readonly Label _progressDetail;
    private readonly Label _progressStep;
    private readonly Label _progressPercent;
    private readonly Label _progressChecklist;
    private readonly Button _cancel;
    private readonly Panel _resultCard;
    private readonly Label _resultTitle;
    private readonly Label _resultDetail;
    private readonly Button _resultPrimary;
    private readonly Button _resultSecondary;
    private readonly TextBox _log;
    private readonly Label _prerequisiteDetail;
    private readonly Button _prerequisiteAction;
    private readonly Label _latestDetail;

    private PrerequisiteState _prerequisites = new(false, "Checking...", false, "Checking...");
    private DetectedState? _state;
    private DiscoveredBackendRelease? _latest;
    private Version? _installedVersion;
    private int _installedRevision;
    private Version? _versionBeforeUpdate;
    private int _revisionBeforeUpdate;
    private Form? _advancedForm;
    private bool _busy;
    private bool _mutationStarted;
    private bool _cancelRequested;
    private bool _closeAfterCancellation;
    private bool _refreshing;
    private bool _suppressAutoRefresh;
    private bool _autoMigrate;
    private bool _autoResume;
    private bool _requestedReleaseConsumed;
    private int _downloadPercent = -1;
    private readonly string? _requestedRelease;
    private readonly bool _elevatedForOfficial;
    private readonly bool _qualification;
    private readonly string? _releaseBaseUrl;
    private readonly string? _apiBaseUrl;
    private readonly string? _setupSourceHash;
    private Process? _helper;
    private readonly System.Windows.Forms.Timer _signalTimer;
    private readonly string _statePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WhatBar", "setup-state.json");
    private readonly string _cancelPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WhatBar", "setup-cancel.request");
    private SetupOperationSnapshot? _signalSnapshot;
    private Action _primaryAction = () => { };
    private Action _resultPrimaryAction = () => { };

    public ConsumerSetupForm(bool autoMigrate = false, bool autoResume = false, string? requestedRelease = null)
    {
        _autoMigrate = autoMigrate;
        _autoResume = autoResume;
        _requestedRelease = string.IsNullOrWhiteSpace(requestedRelease) ? null : requestedRelease.Trim();
#if WHATBAR_QUALIFICATION
        var releaseBase = Environment.GetEnvironmentVariable("WHATBAR_RELEASE_BASE_URL");
        var apiBase = Environment.GetEnvironmentVariable("WHATBAR_API_BASE_URL");
        if (Uri.TryCreate(releaseBase, UriKind.Absolute, out var releaseUri)
            && releaseUri.IsLoopback
            && Uri.TryCreate(apiBase, UriKind.Absolute, out var apiUri)
            && apiUri.IsLoopback)
        {
            _qualification = true;
            _releaseBaseUrl = releaseBase!.TrimEnd('/');
            _apiBaseUrl = apiBase!.TrimEnd('/');
        }
#endif
        _elevatedForOfficial = (autoMigrate || autoResume) && IsAdministrator();
        try
        {
            _setupSourceHash = _environment.GetFileSha256(Application.ExecutablePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _setupSourceHash = null;
        }
        Text = "WhatBar setup";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(680, 600);
        Size = new Size(780, 680);
        BackColor = WindowBack;
        Font = new Font("Segoe UI", 9F);
        TryEnableSystemColorMode();
        _signalTimer = new System.Windows.Forms.Timer { Interval = 200 };
        _signalTimer.Tick += (_, _) => ObserveSignal();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0),
            BackColor = WindowBack,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        Controls.Add(root);
        root.Controls.Add(BuildHeader(), 0, 0);

        _body = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(24, 20, 24, 14),
            BackColor = WindowBack,
        };
        root.Controls.Add(_body, 0, 1);

        _cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            BackColor = WindowBack,
        };
        _cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _body.Controls.Add(_cards);
        _body.Resize += (_, _) => LayoutCards();

        _statusCard = BuildCard("Current setup", out var statusLayout);
        _widBarStatus = AddStatusRow(statusLayout, "WidBar");
        _whatBarStatus = AddStatusRow(statusLayout, "WhatBar");
        _zapFastStatus = AddStatusRow(statusLayout, "Compatible ZapFast");
        _prerequisiteDetail = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 8.75F),
            Margin = new Padding(0, 8, 0, 0),
        };
        statusLayout.Controls.Add(_prerequisiteDetail, 0, statusLayout.RowCount++);
        _prerequisiteAction = LinkButton("", () => OpenFirstPrerequisite());
        _prerequisiteAction.Visible = false;
        statusLayout.Controls.Add(_prerequisiteAction, 0, statusLayout.RowCount++);
        AddCard(_statusCard);

        _actionCard = BuildCard("Next step", out var actionLayout);
        _actionTitle = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 17F),
            ForeColor = Ink,
            Margin = new Padding(0, 0, 0, 4),
        };
        _actionDetail = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(0, 0, 0, 10),
        };
        _latestDetail = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 8.75F),
            Margin = new Padding(0, 0, 0, 12),
        };
        actionLayout.Controls.Add(_actionTitle, 0, actionLayout.RowCount++);
        actionLayout.Controls.Add(_actionDetail, 0, actionLayout.RowCount++);
        actionLayout.Controls.Add(_latestDetail, 0, actionLayout.RowCount++);
        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0),
        };
        _primary = PrimaryButton("Continue", () => _primaryAction());
        actions.Controls.Add(_primary);
        actionLayout.Controls.Add(actions, 0, actionLayout.RowCount++);
        AddCard(_actionCard);

        _progressCard = BuildCard("Update progress", out var progressLayout);
        _progressTitle = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 17F),
            ForeColor = Ink,
            Margin = new Padding(0, 0, 0, 4),
        };
        _progressDetail = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(0, 0, 0, 14),
        };
        _progress = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 10,
            Style = ProgressBarStyle.Continuous,
            Maximum = 100,
            Margin = new Padding(0, 0, 0, 8),
        };
        var progressHeader = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = Color.Transparent,
        };
        progressHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        progressHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _progressStep = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 9F),
            ForeColor = Ink,
        };
        _progressPercent = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 9F),
            ForeColor = Brand,
            TextAlign = ContentAlignment.MiddleRight,
        };
        progressHeader.Controls.Add(_progressStep, 0, 0);
        progressHeader.Controls.Add(_progressPercent, 1, 0);
        _progressChecklist = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Color.FromArgb(55, 65, 81),
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0, 0, 0, 14),
        };
        _cancel = SecondaryButton("Cancel update", () => CancelSetup());
        var progressFooter = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0),
        };
        progressFooter.Controls.Add(_cancel);
        progressFooter.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(480, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 8.75F),
            Margin = new Padding(8, 6, 0, 0),
            Text = "Keep this window open. ZapFast will restart automatically when the update finishes.",
        });
        progressLayout.Controls.Add(_progressTitle, 0, progressLayout.RowCount++);
        progressLayout.Controls.Add(_progressDetail, 0, progressLayout.RowCount++);
        progressLayout.Controls.Add(_progress, 0, progressLayout.RowCount++);
        progressLayout.Controls.Add(progressHeader, 0, progressLayout.RowCount++);
        progressLayout.Controls.Add(_progressChecklist, 0, progressLayout.RowCount++);
        progressLayout.Controls.Add(progressFooter, 0, progressLayout.RowCount++);
        _progressCard.Visible = false;
        AddCard(_progressCard);

        _resultCard = BuildCard("Result", out var resultLayout);
        _resultTitle = new Label
        {
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 17F),
            ForeColor = Good,
            Margin = new Padding(0, 0, 0, 4),
        };
        _resultDetail = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            ForeColor = Muted,
            Font = new Font("Segoe UI", 9.5F),
            Margin = new Padding(0, 0, 0, 14),
        };
        resultLayout.Controls.Add(_resultTitle, 0, resultLayout.RowCount++);
        resultLayout.Controls.Add(_resultDetail, 0, resultLayout.RowCount++);
        var resultActions = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        _resultPrimary = PrimaryButton("Open ZapFast", () => _resultPrimaryAction());
        _resultSecondary = SecondaryButton("Finish", Close);
        resultActions.Controls.Add(_resultPrimary);
        resultActions.Controls.Add(_resultSecondary);
        resultLayout.Controls.Add(resultActions, 0, resultLayout.RowCount++);
        _resultCard.Visible = false;
        AddCard(_resultCard);

        _log = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            Visible = false,
            Font = new Font("Consolas", 8.5F),
        };
        root.Controls.Add(BuildFooter(), 0, 2);

        Shown += async (_, _) =>
        {
            await RefreshAsync();
        };
        Activated += async (_, _) =>
        {
            if (!_busy && !_refreshing && !_suppressAutoRefresh && Visible)
            {
                await RefreshAsync();
            }
        };
        FormClosing += OnFormClosing;
        FormClosed += (_, _) => _signalTimer.Dispose();
    }

    private static void TryEnableSystemColorMode()
    {
        try
        {
            Application.SetColorMode(SystemColorMode.System);
        }
        catch
        {
        }
    }

    private Panel BuildHeader()
    {
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BrandDark,
            Padding = new Padding(28, 18, 28, 12),
        };
        var mark = new Label
        {
            Text = "W",
            Font = new Font("Segoe UI Black", 20F),
            ForeColor = Color.White,
            BackColor = Brand,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(44, 44),
            Location = new Point(28, 23),
        };
        var title = new Label
        {
            Text = "WhatBar setup",
            Font = new Font("Segoe UI Semibold", 20F),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(88, 18),
        };
        var subtitle = new Label
        {
            Text = "Keep the compatible ZapFast backend up to date for your WhatsApp taskbar widget.",
            Font = new Font("Segoe UI", 9.25F),
            ForeColor = Color.FromArgb(203, 225, 247),
            AutoSize = true,
            Location = new Point(90, 51),
        };
        header.Controls.Add(mark);
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        return header;
    }

    private Panel BuildFooter()
    {
        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = WindowBack,
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(CardBorder, 1);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        var links = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(20, 10, 20, 8),
            BackColor = WindowBack,
        };
        links.Controls.Add(LinkButton("Privacy", () => OpenUrl(PrivacyUri)));
        links.Controls.Add(LinkButton("Support", () => OpenUrl(SupportUri)));
        links.Controls.Add(LinkButton("Licenses", ShowLicenses));
        links.Controls.Add(LinkButton("Setup log", OpenLog));
        links.Controls.Add(LinkButton("Advanced options", ShowAdvanced));
        footer.Controls.Add(links);
        return footer;
    }

    private static Panel BuildCard(string title, out TableLayoutPanel layout)
    {
        var card = new CardPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(20, 16, 20, 18),
            Margin = new Padding(0, 0, 0, 14),
            Dock = DockStyle.Top,
        };
        layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            Text = title.ToUpperInvariant(),
            Font = new Font("Segoe UI Semibold", 8F),
            ForeColor = Muted,
            Margin = new Padding(0, 0, 0, 8),
        }, 0, layout.RowCount++);
        card.Controls.Add(layout);
        return card;
    }

    private Label AddStatusRow(TableLayoutPanel layout, string name)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 12, 4),
            BackColor = Color.Transparent,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            AutoSize = true,
            Text = name,
            ForeColor = Muted,
            Font = new Font("Segoe UI", 9.25F),
        }, 0, 0);
        var status = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(480, 0),
            ForeColor = Ink,
            Font = new Font("Segoe UI Semibold", 9.25F),
        };
        row.Controls.Add(status, 1, 0);
        layout.Controls.Add(row, 0, layout.RowCount++);
        return status;
    }

    private void AddCard(Panel card)
    {
        _cards.RowCount++;
        _cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _cards.Controls.Add(card, 0, _cards.RowCount - 1);
    }

    private void LayoutCards()
    {
        var width = Math.Max(320, _body.ClientSize.Width - _body.Padding.Horizontal - 2);
        _cards.Width = width;
        _cards.Left = 0;
        foreach (Control control in _cards.Controls)
        {
            control.Width = width;
        }
    }

    private void ShowOnlyCards(params Panel[] visible)
    {
        foreach (var card in new[] { _statusCard, _actionCard, _progressCard, _resultCard })
        {
            card.Visible = visible.Contains(card);
        }
        LayoutCards();
        _body.AutoScrollPosition = new Point(0, 0);
        _cards.PerformLayout();
    }

    private async Task RefreshAsync(bool force = false)
    {
        if (_refreshing || _busy || (_suppressAutoRefresh && !force))
        {
            return;
        }
        if (force)
        {
            _suppressAutoRefresh = false;
        }
        _refreshing = true;
        try
        {
            _primary.Enabled = false;
            _latestDetail.Text = "Checking the latest compatible release...";
            _prerequisiteDetail.Text = "Checking system prerequisites...";
            var widgetVersion = _state?.WhatBar.Version;
            var snapshot = await Task.Run(async () =>
            {
                var prerequisites = PrerequisiteState.Detect();
                var state = new InstallationDetector(_environment).Detect();
                var build = Path.Combine(
                    _environment.LocalAppData, "Programs", "WhatBar", "ZapFast", "whatbar-build.json");
                var installed = BackendUpdateService.ReadInstalledVersionFrom(build);
                var revision = BackendUpdateService.ReadInstalledRevisionFrom(build);
                if (File.Exists(build) && revision < 1)
                {
                    revision = 1;
                }
                DiscoveredBackendRelease? latest = null;
                Exception? discoveryError = null;
                if (prerequisites.Ready)
                {
                    try
                    {
                        latest = await BackendReleaseDiscovery.FindLatestAsync(
                            state.WhatBar.Version,
                            installed,
                            File.Exists(build) ? revision : 0,
                            _releaseBaseUrl ?? BackendUpdateService.OfficialRepositoryBase,
                            _apiBaseUrl ?? BackendUpdateService.OfficialApiBase,
                            requireAttestation: !_qualification).ConfigureAwait(false);
                    }
                    catch (Exception error)
                    {
                        discoveryError = error;
                    }
                }
                return (prerequisites, state, installed, revision, latest, discoveryError);
            }).ConfigureAwait(true);
            _prerequisites = snapshot.prerequisites;
            _state = snapshot.state;
            _installedVersion = snapshot.installed;
            _installedRevision = snapshot.revision;
            _latest = snapshot.latest;
            ApplyState(snapshot.discoveryError);
            if (_requestedRelease is not null && !_requestedReleaseConsumed)
            {
                _requestedReleaseConsumed = true;
                if (_latest is not null
                    && string.Equals(_latest.Tag, _requestedRelease, StringComparison.Ordinal))
                {
                    BeginInvoke(new Action(() => _primaryAction()));
                }
                else
                {
                    ShowResult(
                        "Selected backend release is unavailable",
                        $"Release {_requestedRelease} is no longer eligible for this WhatBar version. " +
                        "Check again for the current compatible release.",
                        "Check again",
                        async () => await RefreshAsync(force: true),
                        Warn);
                }
            }
        }
        finally
        {
            _refreshing = false;
            _primary.Enabled = true;
        }
    }

    private async Task RefreshLocalStateAsync(bool clearStaleRelease, bool showState = true)
    {
        var snapshot = await Task.Run(() =>
        {
            var state = new InstallationDetector(_environment).Detect();
            var build = Path.Combine(
                _environment.LocalAppData, "Programs", "WhatBar", "ZapFast", "whatbar-build.json");
            var installed = BackendUpdateService.ReadInstalledVersionFrom(build);
            var revision = BackendUpdateService.ReadInstalledRevisionFrom(build);
            if (File.Exists(build) && revision < 1)
            {
                revision = 1;
            }
            return (state, installed, revision);
        }).ConfigureAwait(true);
        _state = snapshot.state;
        _installedVersion = snapshot.installed;
        _installedRevision = snapshot.revision;
        if (clearStaleRelease
            && _latest is not null
            && _installedVersion is not null
            && _installedRevision >= _latest.CompatibilityRevision)
        {
            _latest = null;
        }
        if (showState)
        {
            ApplyState(null);
        }
    }

    private void ApplyState(Exception? discoveryError)
    {
        var state = _state;
        if (state is null)
        {
            return;
        }
        _resultCard.Visible = false;
        _progressCard.Visible = false;
        _actionCard.Visible = true;
        _statusCard.Visible = true;
        _primaryAction = () => { };
        _primary.Visible = true;
        ShowOnlyCards(_statusCard, _actionCard);

        if (!state.WhatBar.Installed)
        {
            SetAction(
                "Install WhatBar from the Microsoft Store first",
                "The compatible backend is a dependency of the WhatBar Store widget. Install WhatBar, then open this setup again from the WhatBar onboarding window or the release page.",
                "Open Microsoft Store",
                () => OpenUrl("ms-windows-store://pdp/?productid=9NFQV9LL7GX1"));
            return;
        }
        _widBarStatus.Text = state.WidBar.Installed
            ? "Installed" + (state.WidBar.Version is null ? string.Empty : " " + state.WidBar.Version)
            : "Not installed";
        _widBarStatus.ForeColor = state.WidBar.Installed ? Good : Warn;
        _whatBarStatus.Text = state.WhatBar.Installed
            ? "Installed" + (state.WhatBar.Version is null ? string.Empty : " " + state.WhatBar.Version)
            : "Not installed";
        _whatBarStatus.ForeColor = state.WhatBar.Installed ? Good : Bad;
        _zapFastStatus.Text = DescribeZapFast();
        _zapFastStatus.ForeColor = state.ZapFast.Compatibility.Count > 0 ? Good : Warn;
        _prerequisiteDetail.Text =
            _prerequisites.DotNetDetail + "  |  " + _prerequisites.VcDetail;
        _prerequisiteDetail.ForeColor = _prerequisites.Ready ? Muted : Warn;
        _prerequisiteAction.Visible = !_prerequisites.Ready;
        _prerequisiteAction.Text = !_prerequisites.DotNetDesktop10
            ? "Install the .NET 10 Desktop Runtime from Microsoft"
            : "Install the Visual C++ x64 Redistributable from Microsoft";
        _latestDetail.Text = _latest is null
            ? discoveryError is null
                ? "No newer compatible release is available."
                : "The release check failed: " + discoveryError.Message
            : $"Available: {_latest.Tag} (ZapFast {_latest.UpstreamVersion}, compatibility revision {_latest.CompatibilityRevision}, {_latest.Channel}).";
        _latestDetail.ForeColor = discoveryError is null ? Muted : Bad;

        if (state.Journal is { Interrupted: true })
        {
            SetAction(
                "Finish the interrupted setup",
                "A previous backend operation did not complete. Resume it to keep the journal, recovery backup and installed files consistent.",
                "Resume setup",
                () => StartResume(state));
            if (_autoResume)
            {
                _autoResume = false;
                BeginInvoke(new Action(() => StartResume(state)));
            }
            return;
        }
        if (!_prerequisites.Ready)
        {
            SetAction(
                "Install the Microsoft prerequisites",
                "The compatible ZapFast backend needs the Microsoft .NET 10 Desktop Runtime (x64) and the Visual C++ 2015-2022 Redistributable (x64). Install them from Microsoft, then return to this window.",
                !_prerequisites.DotNetDesktop10 ? "Get .NET 10 Desktop Runtime" : "Get Visual C++ Redistributable",
                OpenFirstPrerequisite);
            return;
        }
        if (state.ZapFast.Official.Count > 1
            || state.ZapFast.Portable.Count > 0
            || state.ZapFast.Unverified.Count > 0
            || (state.ZapFast.Official.Count > 0 && state.ZapFast.Compatibility.Count > 0)
            || (state.ZapFast.Compatibility.Count > 1))
        {
            SetAction(
                "Resolve the conflicting ZapFast installations",
                DescribeConflicts(),
                "Review installations",
                ShowAdvanced);
            return;
        }
        if (state.ZapFast.Compatibility.Count == 1)
        {
            if (_latest is not null)
            {
                SetAction(
                    "Update ZapFast",
                    $"ZapFast {_latest.UpstreamVersion} (compatibility revision {_latest.CompatibilityRevision}) is available. Setup will back up your WhatsApp profile, replace only the ZapFast program files and restart ZapFast.",
                    "Update ZapFast",
                    () => ConfirmAndRun(state, _latest, replaceOfficial: false));
            }
            else
            {
                var version = _installedVersion is null ? string.Empty : $" {_installedVersion}";
                SetAction(
                    "ZapFast is up to date",
                    $"The installed ZapFast{version} backend is current. Open ZapFast to use it; future updates can also be started from this setup window.",
                    "Open ZapFast",
                    OpenZapFast);
            }
            return;
        }
        if (state.ZapFast.Official.Count == 1)
        {
            SetAction(
                "Migrate your existing ZapFast installation",
                "An official ZapFast installation was detected. The one-time migration replaces its program files with the compatible backend, preserves the existing WhatsApp account and settings, and creates a verified recovery backup first.",
                "Migrate existing ZapFast",
                () => ConfirmAndRun(state, _latest, replaceOfficial: true));
            if (_autoMigrate)
            {
                _autoMigrate = false;
                BeginInvoke(new Action(() => ConfirmAndRun(state, _latest, replaceOfficial: true)));
            }
            return;
        }
        if (_latest is null)
        {
            SetAction(
                "Check for the compatible ZapFast backend",
                discoveryError?.Message
                    ?? "No compatible release is currently available for this WhatBar version. Update WhatBar from the Microsoft Store, then try again.",
                "Check again",
                async () => await RefreshAsync(force: true));
            return;
        }
        SetAction(
            "Install the compatible ZapFast backend",
            $"Setup will download ZapFast {_latest.UpstreamVersion}, verify its published SHA-256 and GitHub attestation, back up your existing WhatsApp data, install the backend, register startup and start ZapFast.",
            "Install compatible ZapFast",
            () => ConfirmAndRun(state, _latest, replaceOfficial: false));
    }

    private string DescribeZapFast()
    {
        var state = _state;
        if (state is null)
        {
            return "Checking...";
        }
        if (state.ZapFast.Compatibility.Count == 1)
        {
            var version = state.ZapFast.Compatibility[0].Version;
            return "Managed backend" + (version is null ? string.Empty : " " + version) +
                (state.ZapFast.Running ? " (running)" : " (not running)");
        }
        if (state.ZapFast.Official.Count == 1)
        {
            var version = state.ZapFast.Official[0].Version;
            return "Official ZapFast" + (version is null ? string.Empty : " " + version) +
                " - migration available";
        }
        if (state.ZapFast.InstalledCount == 0)
        {
            return "Not installed";
        }
        return state.ZapFast.InstalledCount + " conflicting or unverified installation(s)";
    }

    private string DescribeConflicts()
    {
        var state = _state!;
        var parts = new List<string>();
        foreach (var item in state.ZapFast.Official)
        {
            parts.Add("official " + (item.Version?.ToString() ?? "unknown") + " at " + (item.InstallFolder ?? item.ExecutablePath));
        }
        foreach (var item in state.ZapFast.Compatibility)
        {
            parts.Add("managed " + (item.Version?.ToString() ?? "unknown") + " at " + item.InstallFolder);
        }
        foreach (var item in state.ZapFast.Portable)
        {
            parts.Add("portable at " + item.ExecutablePath);
        }
        foreach (var item in state.ZapFast.Unverified)
        {
            parts.Add("unverified at " + (item.InstallFolder ?? item.ExecutablePath));
        }
        return "More than one ZapFast installation was found. WhatBar never removes unrelated installations automatically. Review: " +
            string.Join("; ", parts) + ". Close any running ZapFast, then use Advanced options to inspect the exact plan.";
    }

    private void SetAction(string title, string detail, string primaryText, Action action)
    {
        _actionTitle.Text = title;
        _actionDetail.Text = detail;
        _primary.Text = primaryText;
        _primaryAction = action;
    }

    private static bool IsAdministrator()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private void RequestElevation(string argument)
    {
        var answer = MessageBox.Show(
            this,
            "Removing an official ZapFast installation needs Windows administrator permission.\n\n" +
            "Restart WhatBar setup as administrator? Setup will reopen and ask you to confirm the migration. " +
            "Your account, session, archive and settings are preserved.",
            "Administrator permission required",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button1);
        if (answer != DialogResult.Yes)
        {
            MessageBox.Show(
                this,
                "The official ZapFast installation was not changed. No files were removed.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value;
            var arguments = argument + (string.IsNullOrWhiteSpace(sid) ? string.Empty : " --expected-sid " + sid);
            Process.Start(new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            });
            Close();
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            MessageBox.Show(
                this,
                "Administrator permission was not granted. The official ZapFast installation was not changed.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception error)
        {
            MessageBox.Show(
                this,
                "WhatBar setup could not restart with administrator permission: " + error.Message,
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private async void ConfirmAndRun(
        DetectedState state,
        DiscoveredBackendRelease? release,
        bool replaceOfficial)
    {
        if (_busy)
        {
            return;
        }
        if (release is null)
        {
            MessageBox.Show(
                this,
                "No compatible release is available. Check the release page or try again later.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        if (replaceOfficial && !IsAdministrator())
        {
            RequestElevation("--migrate");
            return;
        }
        var close = state.ZapFast.Running
            ? "\n\nZapFast is currently running. Close it (the setup never force-closes it) before continuing. You can use the Close ZapFast button below."
            : string.Empty;
        var action = replaceOfficial ? "Migrate the official ZapFast installation" : "Install or update the compatible backend";
        var confirmation = MessageBox.Show(
            this,
            action + "?\n\n" +
            "Release: " + release.Tag + "\n" +
            "Channel: " + release.Channel + "\n\n" +
            "The backend and setup utility are unsigned. Windows may warn that the publisher is unknown; Smart App Control may block them. " +
            "The GitHub attestation proves the exact artifact's build provenance, not an Authenticode publisher signature. " +
            "A verified recovery backup of the WhatsApp archive/session data is created first. Your account, settings, startup registration and Store widget are preserved." +
            close,
            "Confirm WhatBar backend setup",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (confirmation != DialogResult.Yes)
        {
            return;
        }
        if (state.ZapFast.Running)
        {
            if (MessageBox.Show(
                    this,
                    "Close the running ZapFast now using its graceful quit command? The setup will not force-close it.",
                    "Close ZapFast",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) == DialogResult.Yes)
            {
                CloseZapFast();
                if (!await WaitForZapFastExitAsync())
                {
                    return;
                }
            }
            else
            {
                MessageBox.Show(
                    this,
                    "Close ZapFast completely, then run the setup again.",
                    "WhatBar setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
        }
        var helper = SetupRegistration.FindUpdateHelper();
        if (helper is null)
        {
            MessageBox.Show(
                this,
                "The WhatBar update helper is missing. Run this setup from the downloaded release ZIP so WhatBar-Installer.exe is next to it, then try again.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }
        var arguments = new List<string> { "update", "--tag", release.Tag, "--yes" };
        if (replaceOfficial)
        {
            arguments.Add("--replace-official");
        }
        var verb = replaceOfficial
            ? "Migrating ZapFast"
            : _installedVersion is null ? "Installing ZapFast" : "Updating ZapFast";
        var target = _installedVersion?.ToString() == release.UpstreamVersion
            && release.CompatibilityRevision > _installedRevision
            ? $"{release.UpstreamVersion} (revision {release.CompatibilityRevision})"
            : release.UpstreamVersion;
        await RunHelperAsync(helper, arguments, verb, target);
    }

    private async void StartResume(DetectedState state)
    {
        if (_busy)
        {
            return;
        }
        if (state.Journal?.Operation == "replace-official" && !IsAdministrator())
        {
            RequestElevation("--resume");
            return;
        }
        var helper = SetupRegistration.FindUpdateHelper();
        if (helper is null)
        {
            MessageBox.Show(
                this,
                "The WhatBar update helper is missing. Run this setup from the downloaded release ZIP.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }
        if (state.ZapFast.Running)
        {
            MessageBox.Show(
                this,
                "Close ZapFast completely before resuming setup.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(
                this,
                "Resume the interrupted backend operation from its journal? The installer will verify the journal, backup and staging state before changing anything.",
                "Resume WhatBar setup",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }
        await RunHelperAsync(helper, ["recover", "--resume", "--apply"], "Resuming setup");
    }

    private void ResetProgressView(string title, string? target)
    {
        _progressTitle.Text = string.IsNullOrWhiteSpace(target) ? title : $"{title} to {target}";
        _progressDetail.Text = "Preparing the verified installer...";
        _progressStep.Text = "Step 1 of 5 · " + ProgressSteps[0];
        _progressPercent.Text = string.Empty;
        _progressChecklist.Text = string.Join(
            Environment.NewLine,
            ProgressSteps.Select((step, index) => (index == 0 ? "● " : "○ ") + step));
        _progress.Value = 5;
        _cancel.Text = "Cancel update";
        _cancel.Visible = true;
        _cancel.Enabled = true;
    }

    private void UpdateProgressView(int activeIndex, int? percent = null, string? detail = null)
    {
        var clamped = Math.Clamp(activeIndex, 0, ProgressSteps.Length);
        var lines = new List<string>(ProgressSteps.Length);
        for (var index = 0; index < ProgressSteps.Length; index++)
        {
            var marker = index < clamped ? "✓" : index == clamped ? "●" : "○";
            lines.Add(marker + "  " + ProgressSteps[index]);
        }
        _progressChecklist.Text = string.Join(Environment.NewLine, lines);
        if (clamped >= ProgressSteps.Length)
        {
            _progressStep.Text = "Finishing up";
            _progressPercent.Text = string.Empty;
            _progress.Value = 100;
        }
        else
        {
            _progressStep.Text = $"Step {clamped + 1} of {ProgressSteps.Length} · {ProgressSteps[clamped]}";
            _progressPercent.Text = percent is null ? string.Empty : $"{Math.Clamp(percent.Value, 0, 100)}%";
            _progress.Value = clamped switch
            {
                0 => 8,
                1 => percent is null ? 20 : 12 + (int)(Math.Clamp(percent.Value, 0, 100) * 0.33),
                2 => 52,
                3 => 68,
                4 => 88,
                _ => 100,
            };
        }
        if (!string.IsNullOrWhiteSpace(detail))
        {
            _progressDetail.Text = detail;
        }
    }

    private async Task RunHelperAsync(string helper, IReadOnlyList<string> arguments, string title, string? target = null)
    {
        _busy = true;
        _mutationStarted = false;
        _cancelRequested = false;
        _closeAfterCancellation = false;
        _signalSnapshot = null;
        _lastSignalPhase = string.Empty;
        _downloadPercent = -1;
        _versionBeforeUpdate = _installedVersion;
        _revisionBeforeUpdate = _installedRevision;
        SetupOperationSignal.Clear(_statePath);
        SetupOperationSignal.Clear(_cancelPath);
        var fullArguments = new List<string>(arguments)
        {
            "--state-file", _statePath,
            "--cancel-file", _cancelPath,
        };
        if (_qualification)
        {
            fullArguments.Add("--qualification");
            fullArguments.Add("--release-base-url");
            fullArguments.Add(_releaseBaseUrl!);
            fullArguments.Add("--api-base-url");
            fullArguments.Add(_apiBaseUrl!);
        }
        ResetProgressView(title, target);
        ShowOnlyCards(_progressCard);
        _log.Clear();
        var command = helper + " " + string.Join(" ", fullArguments.Select(Quote));
        AppendLog("Command: " + command);
        SaveLogHeader(command);
        _signalTimer.Start();
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = helper,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(helper) ?? AppContext.BaseDirectory,
            };
            foreach (var argument in fullArguments)
            {
                info.ArgumentList.Add(argument);
            }
            _helper = new Process { StartInfo = info, EnableRaisingEvents = true };
            _helper.OutputDataReceived += (_, e) => OnHelperLine(e.Data);
            _helper.ErrorDataReceived += (_, e) => OnHelperLine(e.Data);
            _helper.Start();
            _helper.BeginOutputReadLine();
            _helper.BeginErrorReadLine();
            await Task.Run(() => _helper.WaitForExit()).ConfigureAwait(true);
            var code = _helper.ExitCode;
            var snapshot = SetupOperationSignal.Read(_statePath) ?? _signalSnapshot;
            ObserveSignal();
            AppendLog("Exit code: " + code);
            SaveLogLine("Exit code: " + code);
            if (_closeAfterCancellation)
            {
                await FinishAfterCloseRequestAsync(code, snapshot);
                return;
            }
            if (code == 0)
            {
                _progress.Value = 100;
                _busy = false;
                await RefreshLocalStateAsync(clearStaleRelease: true, showState: false);
                if (_elevatedForOfficial)
                {
                    await RelaunchUnelevatedAsync(
                        "The administrator-only migration completed. Setup will reopen without administrator permission for normal per-user updates.");
                    return;
                }
                ShowSuccess();
            }
            else if (code == 3)
            {
                _busy = false;
                await RefreshLocalStateAsync(clearStaleRelease: false, showState: false);
                ShowResult(
                    "Setup cancelled",
                    (snapshot?.Message
                        ?? "The installer cancelled before the backend installation mutation started.")
                    + " Review the current state and run setup again when ready.",
                    "Back",
                    async () => await RefreshAsync(force: true),
                    Muted);
            }
            else if (code == 4)
            {
                _busy = false;
                await RefreshLocalStateAsync(clearStaleRelease: true, showState: false);
                if (_elevatedForOfficial)
                {
                    await RelaunchUnelevatedAsync(
                        "The administrator-only migration completed, but ZapFast did not stay running. Setup will reopen without administrator permission so you can start it normally.");
                    return;
                }
                var current = _installedVersion is null ? string.Empty : $" {_installedVersion}";
                var updated = _versionBeforeUpdate is not null
                    && (_versionBeforeUpdate != _installedVersion || _installedRevision > _revisionBeforeUpdate);
                var running = _state?.ZapFast.Running == true;
                ShowResult(
                    running ? "ZapFast is ready" : updated
                        ? $"ZapFast updated to{current}, but it closed"
                        : "Backend installed, but ZapFast closed",
                    running
                        ? $"The backend files were installed and ZapFast{current} is running. Open ZapFast to finish signing in."
                        : $"The backend files were installed, but ZapFast{current} closed immediately. Choose Open ZapFast to try again; if it closes again, open the Setup log from the footer for details.",
                    "Open ZapFast",
                    OpenZapFast,
                    running ? Good : Warn);
            }
            else
            {
                _busy = false;
                await RefreshLocalStateAsync(clearStaleRelease: false, showState: false);
                var interrupted = _state?.Journal is { Interrupted: true };
                ShowResult(
                    interrupted ? "Setup needs to finish the journaled operation" : "Setup did not complete",
                    (snapshot?.Message
                        ?? LastMeaningfulLine()
                        ?? "The installer returned an error. Review the setup log, fix the cause, then retry.")
                    + (interrupted
                        ? " The journal and recovery backup are preserved; choose Resume setup to finish the authorized operation."
                        : " No journaled operation is recorded. Review the setup log before retrying."),
                    interrupted ? "Resume setup" : "Try again",
                    interrupted
                        ? () => StartResume(_state!)
                        : async () => await RefreshAsync(force: true),
                    Bad);
            }
        }
        catch (Exception error)
        {
            AppendLog("Setup failed: " + error.Message);
            _busy = false;
            await RefreshLocalStateAsync(clearStaleRelease: false, showState: false);
            ShowResult(
                "Setup could not start",
                error.Message + " Open the Setup log for details.",
                "Try again",
                async () => await RefreshAsync(force: true),
                Bad);
        }
        finally
        {
            _busy = false;
            _signalTimer.Stop();
            _helper?.Dispose();
            _helper = null;
            if (_closeAfterCancellation && !IsDisposed)
            {
                BeginInvoke(new Action(Close));
            }
        }
    }

    private async Task FinishAfterCloseRequestAsync(int code, SetupOperationSnapshot? snapshot)
    {
        _busy = false;
        await RefreshLocalStateAsync(clearStaleRelease: false);
        var message = code switch
        {
            0 => "The operation completed before cancellation could be applied. The backend is installed.",
            3 => snapshot?.Message
                ?? "The installer cancelled before the backend installation mutation started.",
            _ => "The operation stopped. Review the setup log; the journal and recovery backup are preserved.",
        };
        MessageBox.Show(
            this,
            message,
            "WhatBar setup",
            MessageBoxButtons.OK,
            code is 0 or 3 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private string _lastSignalPhase = string.Empty;

    private void ObserveSignal()
    {
        if (!_busy)
        {
            return;
        }
        var snapshot = SetupOperationSignal.Read(_statePath);
        if (snapshot is null)
        {
            return;
        }
        _signalSnapshot = snapshot;
        _mutationStarted = snapshot.IsMutating;
        if (snapshot.IsMutating)
        {
            _cancel.Enabled = false;
        }
        if (string.Equals(snapshot.Phase, _lastSignalPhase, StringComparison.Ordinal))
        {
            return;
        }
        _lastSignalPhase = snapshot.Phase;
        switch (snapshot.Phase)
        {
            case "checking":
                UpdateProgressView(0, null, "Checking the approved WhatBar release...");
                break;
            case "downloading":
                UpdateProgressView(
                    1,
                    _downloadPercent >= 0 ? _downloadPercent : 0,
                    "Downloading the exact release asset and checking its digest and attestation...");
                break;
            case "verifying":
                UpdateProgressView(1, null, "Verifying the release digest, GitHub build attestation and backend payload...");
                break;
            case "recovery":
                UpdateProgressView(2, null, "Creating and verifying a recovery backup of your WhatsApp profile...");
                break;
            case "ready":
                UpdateProgressView(3, null, "Preparing the journaled installation...");
                break;
            case "mutating":
                UpdateProgressView(
                    3,
                    null,
                    "Installing the verified backend update. This step must finish without closing setup.");
                break;
            case "restarting":
                UpdateProgressView(4, null, "Starting ZapFast and confirming it stays running...");
                break;
            case "recovering":
                UpdateProgressView(
                    3,
                    null,
                    "Finishing the journaled setup operation. This step must finish without closing setup.");
                break;
            case "cancelled":
                UpdateProgressView(0, null, "Cancellation completed before the backend mutation started.");
                break;
            case "failed":
                _progressDetail.Text = "The operation stopped. Review the setup log.";
                break;
            case "completed":
                UpdateProgressView(ProgressSteps.Length, null, "Finalizing the setup result...");
                break;
            case "verified":
                UpdateProgressView(1, null, "Release verification completed without changing the installation.");
                break;
        }
    }

    private void OnHelperLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnHelperLine(line)));
            return;
        }
        AppendLog(line);
        SaveLogLine(line);
        var progress = ParseProgress(line);
        if (progress is not null)
        {
            _downloadPercent = Math.Clamp(progress.Value, 0, 100);
            if (_lastSignalPhase is "" or "checking" or "downloading")
            {
                _lastSignalPhase = "downloading";
                UpdateProgressView(
                    1,
                    _downloadPercent,
                    "Downloading the exact release asset and checking its digest and attestation...");
            }
        }
    }

    private static int? ParseProgress(string line)
    {
        var marker = line.IndexOf("downloaded ", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return null;
        }
        var text = line[(marker + "downloaded ".Length)..].TrimEnd('%', ' ');
        return int.TryParse(text, out var percent) ? percent : null;
    }

    private static string Quote(string value) =>
        value.Contains(' ') ? '"' + value.Replace("\"", "\\\"") + '"' : value;

    private string? LastMeaningfulLine()
    {
        var lines = _log.Lines
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("Command:", StringComparison.Ordinal))
            .ToArray();
        return lines.LastOrDefault();
    }

    private async Task RelaunchUnelevatedAsync(string message)
    {
        MessageBox.Show(
            this,
            message,
            "WhatBar setup",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        try
        {
            var installed = InstallerPaths.ConsumerSetupPath(_environment.LocalAppData);
            var executable = _environment.FileExists(installed) ? installed : Application.ExecutablePath;
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + executable + "\"",
                UseShellExecute = true,
                WorkingDirectory = AppContext.BaseDirectory,
            });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            MessageBox.Show(
                this,
                "Setup could not reopen without administrator permission: " + error.Message
                + " You can close this window and start WhatBar setup from the Start menu or its install folder.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        Close();
        await Task.CompletedTask;
    }

    private void ShowSuccess()
    {
        var current = _installedVersion;
        var versionText = current is null ? string.Empty : $" {current}";
        var updated = _versionBeforeUpdate is not null
            && (_versionBeforeUpdate != current || _installedRevision > _revisionBeforeUpdate);
        var running = _state?.ZapFast.Running == true;
        var status = running
            ? $"ZapFast{versionText} is installed and running."
            : $"ZapFast{versionText} is installed and will start with Windows.";
        var title = updated ? $"ZapFast updated to{versionText}" : "WhatBar is ready";
        var detail = status + " Open ZapFast to sign in, then add WhatBar from WidBar's Layout page if you have not already.";
        ShowResult(
            title,
            detail,
            "Open ZapFast",
            OpenZapFast,
            Good);
    }

    private void ShowResult(
        string title,
        string detail,
        string primaryText,
        Action primary,
        Color color)
    {
        _resultTitle.Text = title;
        _resultTitle.ForeColor = color;
        _resultDetail.Text = detail;
        _resultPrimary.Text = primaryText;
        _resultPrimaryAction = primary;
        _resultSecondary.Text = "Close";
        ShowOnlyCards(_resultCard);
        _suppressAutoRefresh = true;
    }

    private void ShowAdvanced()
    {
        if (_busy)
        {
            return;
        }
        if (_advancedForm is { IsDisposed: false })
        {
            _advancedForm.Activate();
            return;
        }
        _advancedForm = new Form
        {
            Text = "WhatBar advanced backend options",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(820, 640),
            MinimumSize = new Size(720, 520),
            AutoScaleMode = AutoScaleMode.Dpi,
        };
        var form = new BackendSetupForm { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill };
        _advancedForm.Controls.Add(form);
        form.Show();
        _advancedForm.FormClosed += (_, _) => _advancedForm = null;
        _advancedForm.Show(this);
    }

    private void OpenFirstPrerequisite()
    {
        if (!_prerequisites.DotNetDesktop10)
        {
            OpenUrl(DotNetUri);
        }
        else
        {
            OpenUrl(VcRuntimeUri);
        }
    }

    private void OpenZapFast()
    {
        try
        {
            var exe = Path.Combine(
                _environment.LocalAppData,
                "Programs", "WhatBar", "ZapFast", "zapfast.exe");
            if (!File.Exists(exe))
            {
                MessageBox.Show(
                    this,
                    "The compatible ZapFast backend is not installed.",
                    "WhatBar setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                UseShellExecute = true,
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                this,
                "ZapFast could not be started: " + error.Message,
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void CloseZapFast()
    {
        try
        {
            var exe = Path.Combine(
                _environment.LocalAppData,
                "Programs", "WhatBar", "ZapFast", "zapfast.exe");
            if (!File.Exists(exe))
            {
                return;
            }
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "quit",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            });
            process?.WaitForExit(10000);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            AppendLog("Could not close ZapFast: " + error.Message);
        }
    }

    private async Task<bool> WaitForZapFastExitAsync()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var running = Process.GetProcessesByName("zapfast").Any();
            if (!running)
            {
                return true;
            }
            await Task.Delay(500);
        }
        MessageBox.Show(
            this,
            "ZapFast is still running. Close it completely, then retry.",
            "WhatBar setup",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        return false;
    }

    private void CancelSetup()
    {
        if (!_busy)
        {
            return;
        }
        var snapshot = SetupOperationSignal.Read(_statePath) ?? _signalSnapshot;
        if (snapshot?.IsMutating == true || _mutationStarted)
        {
            MessageBox.Show(
                this,
                "The journaled installation or recovery has started. It must finish so the journal, recovery backup and installed files stay consistent. Setup will not stop it.",
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }
        if (_cancelRequested)
        {
            return;
        }
        _cancelRequested = true;
        _cancel.Enabled = false;
        _progressDetail.Text = "Cancellation requested. Waiting for the installer to stop safely...";
        try
        {
            SetupOperationSignal.RequestCancellation(_cancelPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _cancelRequested = false;
            _cancel.Enabled = true;
            MessageBox.Show(
                this,
                "The cancellation request could not be delivered: " + error.Message,
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void OpenLog()
    {
        var path = Environment.ExpandEnvironmentVariables(LogPath);
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            if (!File.Exists(path))
            {
                File.WriteAllText(path, "No setup activity was recorded yet." + Environment.NewLine);
            }
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                this,
                "The setup log could not be opened: " + error.Message,
                "WhatBar setup",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private static void SaveLogHeader(string command)
    {
        try
        {
            var path = Environment.ExpandEnvironmentVariables(LogPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(
                path,
                Environment.NewLine +
                "=== " + DateTimeOffset.Now.ToString("O") + " ===" + Environment.NewLine +
                command + Environment.NewLine);
        }
        catch
        {
        }
    }

    private static void SaveLogLine(string line)
    {
        try
        {
            File.AppendAllText(
                Environment.ExpandEnvironmentVariables(LogPath),
                line + Environment.NewLine);
        }
        catch
        {
        }
    }

    private void AppendLog(string line)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => AppendLog(line)));
            return;
        }
        _log.AppendText(line + Environment.NewLine);
    }

    private void ShowLicenses()
    {
        MessageBox.Show(
            this,
            "WhatBar is MIT-licensed. The backend release ZIP contains the exact third-party notices, SBOM and corresponding source. Microsoft .NET and Visual C++ runtimes remain under Microsoft's own terms.",
            "Licenses and notices",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private static void OpenUrl(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception)
        {
        }
    }

    private static Button PrimaryButton(string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Padding = new Padding(16, 7, 16, 7),
            BackColor = Brand,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 9.5F),
            Margin = new Padding(0),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(12, 92, 162);
        button.Click += (_, _) => action();
        return button;
    }

    private static Button SecondaryButton(string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Padding = new Padding(12, 5, 12, 5),
            BackColor = Surface,
            ForeColor = Ink,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(8, 0, 0, 0),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderColor = CardBorder;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = SurfaceMuted;
        button.Click += (_, _) => action();
        return button;
    }

    private static Button LinkButton(string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Brand,
            Font = new Font("Segoe UI", 8.75F),
            Margin = new Padding(0, 0, 16, 0),
            Padding = new Padding(0),
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.Transparent;
        button.Click += (_, _) => action();
        return button;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_busy)
        {
            var snapshot = SetupOperationSignal.Read(_statePath) ?? _signalSnapshot;
            if (snapshot?.IsMutating == true || _mutationStarted)
            {
                MessageBox.Show(
                    this,
                    "The journaled installation or recovery has started and must finish. Setup will not stop it; keep this window open until the operation completes.",
                    "WhatBar setup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                e.Cancel = true;
                return;
            }
            if (!_cancelRequested)
            {
                var result = MessageBox.Show(
                    this,
                    "Cancel setup and close when the installer stops safely? The installer will finish its current safe step and report the actual resulting state.",
                    "WhatBar setup",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _cancelRequested = true;
                _closeAfterCancellation = true;
                _cancel.Enabled = false;
                _progressDetail.Text = "Cancellation requested. Setup will close when the installer stops safely...";
                try
                {
                    SetupOperationSignal.RequestCancellation(_cancelPath);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show(
                        this,
                        "The cancellation request could not be delivered: " + error.Message,
                        "WhatBar setup",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            e.Cancel = true;
            return;
        }
        _advancedForm?.Close();
    }

    private sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            BackColor = Surface;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
        }

        protected override void OnResize(EventArgs eventArgs)
        {
            base.OnResize(eventArgs);
            UpdateRegion();
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            base.OnPaint(eventArgs);
            if (Width < 2 || Height < 2)
            {
                return;
            }
            eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), 12);
            using var pen = new Pen(CardBorder, 1);
            eventArgs.Graphics.DrawPath(pen, path);
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 1)
            {
                return;
            }
            using var path = RoundedRectangle(new Rectangle(0, 0, Width, Height), 12);
            Region = new Region(path);
        }

        private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            var diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
