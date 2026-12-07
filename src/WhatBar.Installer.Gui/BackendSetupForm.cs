using WhatBar.Installer;

namespace WhatBar.Installer.Gui;

/// <summary>
/// Thin backend-only setup front end. All planning, validation, staging,
/// journaling, recovery and startup ownership stay in the qualified installer
/// engine; this form collects inputs on the UI thread, reviews one immutable
/// plan and only applies that exact plan after confirmation.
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
    private readonly Button _payloadBrowse = new();
    private readonly Button _recoveryBrowse = new();
    private readonly Button _review = new();
    private readonly Button _apply = new();
    private readonly Button _status = new();
    private readonly Button _uninstall = new();
    private readonly Button _resume = new();
    private readonly Button _clear = new();

    private bool _initializing = true;
    private bool _busy;
    private InstallPlan? _reviewedPlan;
    private InstallRequest? _reviewedRequest;

    public BackendSetupForm()
    {
        _environment = new LoggingInstallerEnvironment(_inner, AppendLog);
        Text = "WhatBar backend setup";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(720, 520);
        Size = new Size(780, 600);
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
        for (var row = 0; row < 7; row++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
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
                   "Compare the published SHA-256 checksums with the exact files you downloaded before continuing; a GitHub attestation is additional provenance only when it covers those exact hashes. This tool does not claim Authenticode or an independently verified publisher identity.",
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
        _payloadBrowse.Text = "Browse...";
        _payloadBrowse.AutoSize = true;
        _payloadBrowse.Click += (_, _) => BrowseFolder(_payload);
        payloadRow.Controls.Add(_payload, 0, 0);
        payloadRow.Controls.Add(_payloadBrowse, 1, 0);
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
        _recoveryBrowse.Text = "Browse...";
        _recoveryBrowse.AutoSize = true;
        _recoveryBrowse.Click += (_, _) => BrowseFile(_recovery);
        recoveryRow.Controls.Add(_recovery, 0, 0);
        recoveryRow.Controls.Add(_recoveryBrowse, 1, 0);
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
        ConfigureButton(_resume, "Resume recovery", ResumeAsync);
        ConfigureButton(_clear, "Clear journal", ClearJournalAsync);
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
        _payload.TextChanged += InputsChanged;
        _version.TextChanged += InputsChanged;
        _recovery.TextChanged += InputsChanged;
        _startup.CheckedChanged += InputsChanged;
        FormClosing += OnFormClosing;

        AutoDetectPayload();
        _initializing = false;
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

    private void AutoDetectPayload()
    {
        var candidates = PayloadLocator.Find(AppContext.BaseDirectory);
        if (candidates.Count == 1)
        {
            _payload.Text = candidates[0];
            AppendLog("Detected backend payload beside the setup utility: " + candidates[0]);
        }
        else if (candidates.Count > 1)
        {
            AppendLog("More than one backend payload folder was found beside the setup utility. Choose the intended folder.");
        }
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

    private void InputsChanged(object? sender, EventArgs e)
    {
        if (_initializing)
        {
            return;
        }
        var hadReview = _reviewedPlan is not null;
        InvalidateReview(hadReview ? "Inputs changed. Review the exact plan again before applying." : null);
    }

    private void InvalidateReview(string? reason)
    {
        _reviewedPlan = null;
        _reviewedRequest = null;
        _apply.Enabled = false;
        if (reason is not null)
        {
            AppendLog(reason);
        }
    }

    private InstallRequest CaptureInstallRequest(bool apply) => new()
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
        if (_busy)
        {
            return;
        }

        var request = CaptureInstallRequest(apply: false);
        var plan = await RunAsync("Reviewing the backend plan...",
            () => new InstallerPlanner(_environment).Plan(request));
        if (plan is null)
        {
            return;
        }

        _reviewedPlan = plan;
        _reviewedRequest = request;
        PrintPlan(plan);
        _apply.Enabled = plan.CanApply;
    }

    private async void ApplyAsync()
    {
        if (_busy || _reviewedPlan is null || _reviewedRequest is null)
        {
            AppendLog("Review the plan first.");
            return;
        }

        var current = CaptureInstallRequest(apply: false);
        if (current != _reviewedRequest)
        {
            InvalidateReview("Inputs changed. Review the exact plan again before applying.");
            return;
        }

        var checkedPlan = await RunAsync("Revalidating the reviewed plan...",
            () => new InstallerPlanner(_environment).Plan(current));
        if (checkedPlan is null)
        {
            return;
        }

        if (!checkedPlan.CanApply || !SamePlan(_reviewedPlan, checkedPlan))
        {
            _reviewedPlan = checkedPlan;
            _reviewedRequest = current;
            _apply.Enabled = checkedPlan.CanApply;
            PrintPlan(checkedPlan);
            AppendLog("The machine state or plan changed. Review the updated plan before applying.");
            return;
        }

        if (!Confirm(checkedPlan, "Apply backend operation"))
        {
            return;
        }

        var request = current with { Apply = true };
        var ok = await RunAsync("Applying the reviewed backend plan...",
            () => new InstallerExecutor(_environment).Execute(checkedPlan, request));
        AppendLog(ok == true
            ? "Backend operation completed."
            : "Backend operation did not complete; review the log and journal.");
        if (ok == true)
        {
            InstallUpdateCli();
        }
        InvalidateReview("Review again before another operation.");
    }

    private void InstallUpdateCli()
    {
        try
        {
            var source = Path.Combine(AppContext.BaseDirectory, "WhatBar-Installer.exe");
            if (!File.Exists(source))
            {
                AppendLog("Update CLI was not beside the setup utility; use the release ZIP for the next update.");
                return;
            }
            var target = Path.Combine(
                InstallerPaths.ZapFastProgramRoot(_environment.LocalAppData),
                "WhatBar-Installer.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
            AppendLog("Update CLI installed for the WhatBar update notification.");
        }
        catch (Exception error)
        {
            AppendLog("Update CLI could not be installed: " + error.Message);
        }
    }

    private async void ShowStatus()
    {
        if (_busy)
        {
            return;
        }

        var state = await RunAsync("Reading installer status...",
            () => new InstallationDetector(_environment).Detect());
        if (state is null)
        {
            return;
        }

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
            AppendLog("Existing profile: " + profile);
        }
        if (state.Journal is not null)
        {
            AppendLog($"Journal: schema {state.Journal.Schema}, {state.Journal.Status}, {state.Journal.Operation} ({state.Journal.OperationId}), resumable {state.Journal.CanResume}");
        }
    }

    private async void UninstallAsync()
    {
        if (_busy)
        {
            return;
        }

        var request = new InstallRequest
        {
            ZapFastOnly = true,
            Uninstall = true,
            UninstallZapFast = true,
            Apply = false,
        };
        var plan = await RunAsync("Planning the backend uninstall...",
            () => new InstallerPlanner(_environment).Plan(request));
        if (plan is null)
        {
            return;
        }
        PrintPlan(plan);
        if (!plan.CanApply)
        {
            AppendLog("Uninstall is blocked; no changes made.");
            return;
        }
        if (!Confirm(plan, "Uninstall backend"))
        {
            return;
        }

        var ok = await RunAsync("Removing the backend...",
            () => new InstallerExecutor(_environment).Execute(plan, request with { Apply = true }));
        AppendLog(ok == true ? "Backend uninstall completed." : "Backend uninstall did not complete.");
        InvalidateReview(null);
    }

    private async void ResumeAsync()
    {
        if (_busy)
        {
            return;
        }

        var request = new InstallRequest
        {
            ZapFastOnly = true,
            Recover = true,
            RecoverResume = true,
            Apply = false,
        };
        var plan = await RunAsync("Planning the recorded backend recovery...",
            () => new InstallerPlanner(_environment).Plan(request));
        if (plan is null)
        {
            return;
        }
        PrintPlan(plan);
        if (!plan.CanApply)
        {
            AppendLog("Recovery is blocked; no changes made.");
            return;
        }
        if (!Confirm(plan, "Resume backend recovery"))
        {
            return;
        }

        var ok = await RunAsync("Resuming the recorded backend operation...",
            () => new InstallerExecutor(_environment).Execute(plan, request with { Apply = true }));
        AppendLog(ok == true ? "Recovery operation completed." : "Recovery operation did not complete.");
        InvalidateReview(null);
    }

    private async void ClearJournalAsync()
    {
        if (_busy)
        {
            return;
        }

        var state = await RunAsync("Reading the recovery journal...",
            () => new InstallationDetector(_environment).Detect());
        if (state?.Journal is not { } journal)
        {
            AppendLog("There is no interrupted journal to clear.");
            return;
        }
        if (MessageBox.Show(
                this,
                $"Clear the recovery journal for operation {journal.Operation} ({journal.OperationId})?\n\n" +
                "This only discards the recovery record. It does not restore or roll back any installation and does not undo completed actions. " +
                "Backend and widget files are not changed.",
                "Clear journal",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        var request = new InstallRequest
        {
            ZapFastOnly = true,
            Recover = true,
            RecoverClear = true,
            ConfirmJournalClear = true,
            Apply = false,
        };
        var plan = await RunAsync("Planning the journal clear...",
            () => new InstallerPlanner(_environment).Plan(request));
        if (plan is null)
        {
            return;
        }
        PrintPlan(plan);
        if (!plan.CanApply)
        {
            AppendLog("Clear is blocked; the journal was not changed.");
            return;
        }
        if (!Confirm(plan, "Clear journal"))
        {
            return;
        }

        var ok = await RunAsync("Clearing the journal...",
            () => new InstallerExecutor(_environment).Execute(plan, request with { Apply = true }));
        AppendLog(ok == true
            ? "Journal cleared. No installation was restored or rolled back."
            : "Journal clear did not complete.");
        InvalidateReview(null);
    }

    private async Task<T?> RunAsync<T>(string message, Func<T> work)
    {
        SetBusy(true);
        AppendLog(message);
        try
        {
            return await Task.Run(work);
        }
        catch (Exception error)
        {
            AppendLog("Operation failed: " + error.Message);
            return default;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UseWaitCursor = busy;
        _payload.Enabled = !busy;
        _version.Enabled = !busy;
        _recovery.Enabled = !busy;
        _startup.Enabled = !busy;
        _payloadBrowse.Enabled = !busy;
        _recoveryBrowse.Enabled = !busy;
        _review.Enabled = !busy;
        _status.Enabled = !busy;
        _uninstall.Enabled = !busy;
        _resume.Enabled = !busy;
        _clear.Enabled = !busy;
        _apply.Enabled = !busy && _reviewedPlan is { CanApply: true };
    }

    private bool Confirm(InstallPlan plan, string title)
    {
        var changes = plan.Actions.Where(action => action.Mutates).Select(action => "- " + action.Description).ToList();
        var body = $"Operation: {plan.Operation}\n\n" +
                   (changes.Count == 0 ? "No file changes are planned." : string.Join(Environment.NewLine, changes)) +
                   "\n\nThe Microsoft Store WhatBar widget and WidBar are not touched. The backend and setup utility are unsigned.";
        return MessageBox.Show(this, body, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_busy)
        {
            return;
        }
        e.Cancel = true;
        MessageBox.Show(
            this,
            "A backend operation is running. Wait for it to finish before closing; the installer must not be interrupted between journaled steps.",
            "Backend operation running",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private void PrintPlan(InstallPlan plan)
    {
        AppendLog("Operation: " + plan.Operation);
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

    private static bool SamePlan(InstallPlan left, InstallPlan right)
    {
        if (!string.Equals(left.Operation, right.Operation, StringComparison.Ordinal)
            || !string.Equals(left.StateFingerprint, right.StateFingerprint, StringComparison.Ordinal)
            || left.CanApply != right.CanApply
            || left.Actions.Count != right.Actions.Count)
        {
            return false;
        }
        for (var index = 0; index < left.Actions.Count; index++)
        {
            var a = left.Actions[index];
            var b = right.Actions[index];
            if (a.Kind != b.Kind
                || a.Mutates != b.Mutates
                || !string.Equals(a.Target, b.Target, StringComparison.Ordinal)
                || !string.Equals(a.Identity, b.Identity, StringComparison.Ordinal)
                || !string.Equals(a.Description, b.Description, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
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
