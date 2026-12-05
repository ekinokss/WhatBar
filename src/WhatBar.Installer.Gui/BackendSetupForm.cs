using System.Diagnostics;
using WhatBar.Installer;

namespace WhatBar.Installer.Gui;

/// <summary>
/// Thin backend-only setup front end. All planning, validation, staging,
/// journaling, recovery and startup ownership stay in the qualified installer
/// engine; this form only collects paths, shows the plan and asks to apply it.
/// </summary>
internal sealed class BackendSetupForm : Form
{
    private readonly WindowsInstallerEnvironment _inner = new();
    private readonly LoggingInstallerEnvironment _environment;
    private readonly TextBox _payload = new();
    private readonly TextBox _version = new();
    private readonly TextBox _recovery = new();
    private readonly CheckBox _startup = new();
    private readonly TextBox _log = new();
    private readonly Button _review = new();
    private readonly Button _apply = new();
    private readonly Button _status = new();
    private readonly Button _uninstall = new();
    private readonly Button _resume = new();
    private readonly Button _clear = new();

    private InstallPlan? _reviewedPlan;
    private InstallRequest? _reviewedRequest;

    public BackendSetupForm()
    {
        _environment = new LoggingInstallerEnvironment(_inner, AppendLog);
        Text = "WhatBar backend setup";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 680);
        Size = new Size(820, 760);
        Font = new Font("Segoe UI", 9F);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 2,
            RowCount = 8,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = new Label
        {
            Text = "WhatBar compatible ZapFast backend",
            Font = new Font("Segoe UI Semibold", 16F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
        };
        layout.Controls.Add(title, 0, 0);
        layout.SetColumnSpan(title, 2);

        var disclosure = new Label
        {
            Text = "Backend only. This tool does not install, register, update or uninstall the Microsoft Store WhatBar widget or WidBar.\n\n" +
                   "This setup tool and the backend are unsigned. Windows may warn that the publisher is unknown, and Smart App Control may block them. " +
                   "Verify the release SHA-256 and GitHub attestation before continuing. This tool does not claim Authenticode or an independently verified publisher identity.",
            AutoSize = false,
            Height = 96,
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(255, 255, 236),
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(8),
            Margin = new Padding(0, 0, 0, 12),
        };
        layout.Controls.Add(disclosure, 0, 1);
        layout.SetColumnSpan(disclosure, 2);

        layout.Controls.Add(FieldLabel("Backend payload"), 0, 2);
        var payloadRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        payloadRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        payloadRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _payload.Dock = DockStyle.Fill;
        _payload.PlaceholderText = "Extracted ZapFast-<version>-whatbar-compat folder";
        var payloadBrowse = new Button { Text = "Browse...", AutoSize = true };
        payloadBrowse.Click += (_, _) => BrowseFolder(_payload);
        payloadRow.Controls.Add(_payload, 0, 0);
        payloadRow.Controls.Add(payloadBrowse, 1, 0);
        layout.Controls.Add(payloadRow, 1, 2);

        layout.Controls.Add(FieldLabel("Expected version"), 0, 3);
        _version.Text = "0.21.3";
        _version.Dock = DockStyle.Fill;
        layout.Controls.Add(_version, 1, 3);

        layout.Controls.Add(FieldLabel("Recovery plan"), 0, 4);
        var recoveryRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        recoveryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recoveryRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _recovery.Dock = DockStyle.Fill;
        _recovery.PlaceholderText = "Required when an existing WhatsApp profile is detected";
        var recoveryBrowse = new Button { Text = "Browse...", AutoSize = true };
        recoveryBrowse.Click += (_, _) => BrowseFile(_recovery);
        recoveryRow.Controls.Add(_recovery, 0, 0);
        recoveryRow.Controls.Add(recoveryBrowse, 1, 0);
        layout.Controls.Add(recoveryRow, 1, 4);

        _startup.Text = "Create the WhatBar-owned ZapFast startup entry";
        _startup.Checked = true;
        _startup.AutoSize = true;
        layout.Controls.Add(_startup, 1, 5);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 10, 0, 10),
        };
        ConfigureButton(_review, "Review plan", ReviewAsync);
        ConfigureButton(_apply, "Install / Update", ApplyAsync);
        ConfigureButton(_status, "Status", ShowStatus);
        ConfigureButton(_uninstall, "Uninstall backend", UninstallAsync);
        ConfigureButton(_resume, "Resume recovery", () => RecoverAsync(resume: true));
        ConfigureButton(_clear, "Clear journal", () => RecoverAsync(resume: false));
        _apply.Enabled = false;
        buttons.Controls.AddRange([_review, _apply, _status, _uninstall, _resume, _clear]);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);

        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.Dock = DockStyle.Fill;
        _log.BackColor = Color.FromArgb(250, 250, 250);
        _log.Font = new Font("Consolas", 8.5F);
        layout.Controls.Add(_log, 0, 7);
        layout.SetColumnSpan(_log, 2);

        Controls.Add(layout);
        AppendLog("Ready. Review the plan before applying. The installer never starts ZapFast.");
        Shown += (_, _) => ShowStatus();
    }

    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 6, 8, 6),
    };

    private static void ConfigureButton(Button button, string text, Action action)
    {
        button.Text = text;
        button.AutoSize = true;
        button.Margin = new Padding(0, 0, 8, 0);
        button.Click += (_, _) => action();
    }

    private void BrowseFolder(TextBox target)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select the extracted compatible ZapFast payload folder",
            UseDescriptionForTitle = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            target.Text = dialog.SelectedPath;
        }
    }

    private void BrowseFile(TextBox target)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Select the verified recovery plan",
            Filter = "Recovery plan (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            target.Text = dialog.FileName;
        }
    }

    private InstallRequest BuildInstallRequest(bool apply) => new()
    {
        ZapFastOnly = true,
        ZapFastSourceDirectory = NullIfWhite(_payload.Text),
        ExpectedZapFastVersion = NullIfWhite(_version.Text),
        RecoveryPlanPath = NullIfWhite(_recovery.Text),
        NoStartup = !_startup.Checked,
        Apply = apply,
    };

    private async void ReviewAsync()
    {
        await RunAsync("Reviewing the backend plan...", () =>
        {
            var request = BuildInstallRequest(apply: false);
            var plan = new InstallerPlanner(_environment).Plan(request);
            BeginInvoke(() =>
            {
                _reviewedPlan = plan;
                _reviewedRequest = request;
                _apply.Enabled = plan.CanApply;
                PrintPlan(plan);
            });
        });
    }

    private async void ApplyAsync()
    {
        if (_reviewedPlan is null || _reviewedRequest is null)
        {
            AppendLog("Review the plan first.");
            return;
        }

        var request = _reviewedRequest with { Apply = true };
        if (MessageBox.Show(
                this,
                "Apply the reviewed backend plan?\n\nThe Microsoft Store widget is not touched. The backend is unsigned.",
                "Apply backend plan",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        await RunAsync("Applying the backend plan...", () =>
        {
            var ok = new InstallerExecutor(_environment).Execute(_reviewedPlan, request);
            AppendLog(ok ? "Backend operation completed." : "Backend operation did not complete; review the log and journal.");
            _reviewedPlan = null;
            _reviewedRequest = null;
            BeginInvoke(() => _apply.Enabled = false);
        });
    }

    private void ShowStatus()
    {
        try
        {
            var state = new InstallationDetector(_environment).Detect();
            AppendLog($"WidBar: {(state.WidBar.Installed ? state.WidBar.Version?.ToString() ?? "installed" : "not installed")}");
            AppendLog($"WhatBar Store package: {(state.WhatBar.Installed ? state.WhatBar.Version?.ToString() ?? "installed" : "not installed")}");
            AppendLog($"ZapFast installations: {state.ZapFast.InstalledCount}");
            foreach (var installation in state.ZapFast.Official
                         .Concat(state.ZapFast.Compatibility)
                         .Concat(state.ZapFast.Portable)
                         .Concat(state.ZapFast.Unverified))
            {
                AppendLog($"  [{installation.Kind}] {installation.Version?.ToString() ?? "unknown"} {installation.ExecutablePath}");
            }
            AppendLog($"ZapFast running: {state.ZapFast.Running}");
            foreach (var profile in state.ProfileDirectories)
            {
                AppendLog($"Existing profile: {profile}");
            }
            if (state.Journal is not null)
            {
                AppendLog($"Journal: schema {state.Journal.Schema}, {state.Journal.Status}, {state.Journal.Operation}, resumable {state.Journal.CanResume}");
            }
        }
        catch (Exception error)
        {
            AppendLog("Status failed: " + error.Message);
        }
    }

    private async void UninstallAsync()
    {
        if (MessageBox.Show(
                this,
                "Remove only the compatible ZapFast backend and its WhatBar-owned startup entry?\n\nThe Microsoft Store widget and WhatsApp profile are preserved.",
                "Uninstall backend",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        await RunAsync("Planning the backend uninstall...", () =>
        {
            var request = new InstallRequest
            {
                ZapFastOnly = true,
                Uninstall = true,
                UninstallZapFast = true,
                Apply = true,
            };
            var plan = new InstallerPlanner(_environment).Plan(request);
            PrintPlan(plan);
            if (!plan.CanApply)
            {
                AppendLog("Uninstall is blocked; no changes made.");
                return;
            }
            AppendLog(new InstallerExecutor(_environment).Execute(plan, request)
                ? "Backend uninstall completed."
                : "Backend uninstall did not complete.");
        });
    }

    private async void RecoverAsync(bool resume)
    {
        await RunAsync(resume ? "Resuming the recorded operation..." : "Clearing the journal...", () =>
        {
            var request = new InstallRequest
            {
                ZapFastOnly = true,
                Recover = true,
                RecoverResume = resume,
                RecoverClear = !resume,
                Apply = true,
            };
            var plan = new InstallerPlanner(_environment).Plan(request);
            PrintPlan(plan);
            if (!plan.CanApply)
            {
                AppendLog("Recovery is blocked; no changes made.");
                return;
            }
            AppendLog(new InstallerExecutor(_environment).Execute(plan, request)
                ? "Recovery operation completed."
                : "Recovery operation did not complete.");
        });
    }

    private async Task RunAsync(string message, Action work)
    {
        SetBusy(true);
        AppendLog(message);
        try
        {
            await Task.Run(work);
        }
        catch (Exception error)
        {
            AppendLog("Operation failed: " + error.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        UseWaitCursor = busy;
        foreach (var button in new[] { _review, _apply, _status, _uninstall, _resume, _clear })
        {
            button.Enabled = !busy && (button != _apply || _reviewedPlan is not null);
        }
    }

    private void PrintPlan(InstallPlan plan)
    {
        AppendLog("Plan:");
        foreach (var action in plan.Actions)
        {
            AppendLog($"  [{(action.Mutates ? "change" : "info")}] {action.Description}");
        }
        if (plan.Blockers.Count == 0)
        {
            AppendLog("No blockers.");
            return;
        }
        AppendLog("Blockers:");
        foreach (var blocker in plan.Blockers)
        {
            AppendLog("  - " + blocker);
        }
    }

    private void AppendLog(string message)
    {
        if (IsDisposed)
        {
            return;
        }
        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(AppendLog), message);
            return;
        }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private static string? NullIfWhite(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
