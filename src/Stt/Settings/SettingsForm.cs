using Stt.Config;

namespace Stt.Settings;

/// <summary>
/// Modeless Settings Window shell with General, Vocabulary, Models, and Diagnostics tabs.
/// Controls are thin bindings over SettingsPresenter; no Save/Cancel buttons.
/// </summary>
public sealed partial class SettingsForm : Form, ISettingsWindow
{
    private readonly SettingsPresenter _presenter;
    private readonly ModelsDiagnosticsPresenter? _models;
    private readonly Form? _owner;
    private bool _syncing;
    private bool _closingApproved;
    private bool _closeInProgress;

    private readonly HotkeyCaptureControl _hotkeyBox;
    private readonly FlowLayoutPanel _hotkeyErrorPanel;
    private readonly Label _hotkeyErrorLabel;
    private readonly Button _hotkeyRetryButton;

    private readonly CheckBox _autostartCheck;
    private readonly FlowLayoutPanel _autostartErrorPanel;
    private readonly Label _autostartErrorLabel;
    private readonly Button _autostartRetryButton;

    private readonly NumericUpDown _silenceNumeric;
    private readonly Label _silenceReadoutLabel;
    private readonly FlowLayoutPanel _silenceErrorPanel;
    private readonly Label _silenceErrorLabel;
    private readonly Button _silenceRetryButton;

    private readonly Button _resetButton;

    private readonly TextBox _vocabularyBox;
    private readonly Label _vocabularyStatsLabel;
    private readonly Label _vocabularyWarningLabel;
    private readonly FlowLayoutPanel _vocabularyErrorPanel;
    private readonly Label _vocabularyErrorLabel;
    private readonly Button _vocabularyRetryButton;

    private readonly Label _setupBanner;

    // Models controls (created only when a models presenter is supplied).
    private Label _modelsGpuLabel = null!;
    private Label _modelsVramLabel = null!;
    private Label _modelsFreeDiskLabel = null!;
    private Label _modelsRuntimeLabel = null!;
    private Label _modelsActiveModelLabel = null!;
    private Panel _modelsGuidancePanel = null!;
    private TextBox _modelsGuidanceBox = null!;
    private Button _modelsCopyGuidanceButton = null!;
    private Label _modelsRestartRequiredLabel = null!;
    private Button _modelsRestartButton = null!;
    private Label _modelsRestartErrorLabel = null!;
    private FlowLayoutPanel _modelsCatalogFlow = null!;
    private ProgressBar _modelsDownloadProgressBar = null!;
    private Label _modelsDownloadProgressLabel = null!;
    private Button _modelsCancelDownloadButton = null!;
    private Button _modelsRetryDownloadButton = null!;
    private Label _modelsDownloadErrorLabel = null!;
    private FlowLayoutPanel _modelsInstalledFlow = null!;
    private Label _modelsVadLabel = null!;
    private Label _modelsVadRepairMessageLabel = null!;
    private Button _modelsRepairVadButton = null!;
    private Label _modelsActivationErrorLabel = null!;
    private Button _modelsActivationRetryButton = null!;
    private FlowLayoutPanel _modelsActivationErrorPanel = null!;
    private Label _modelsDeleteErrorLabel = null!;
    private Button _modelsDeleteRetryButton = null!;
    private FlowLayoutPanel _modelsDeleteErrorPanel = null!;
    private Label _modelsStatusLabel = null!;

    public SettingsForm(
        SettingsPresenter presenter,
        Form? owner = null,
        ModelsDiagnosticsPresenter? modelsDiagnostics = null)
    {
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
        _models = modelsDiagnostics;
        _owner = owner;

        Name = "SttSettingsForm";
        Text = "stt Settings";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(660, 540);
        Size = new Size(820, 700);
        AppIcon.Apply(this);

        _presenter.Confirm = ShowConfirm;
        _presenter.ResolveConflict = ShowConflictPrompt;
        if (_models is not null)
        {
            _models.Confirm = ShowConfirm;
            _models.ResolveConflict = ShowConflictPrompt;
        }

        _hotkeyBox = new HotkeyCaptureControl { Name = "HotkeyCaptureBox", Dock = DockStyle.Fill };
        _hotkeyBox.GestureCaptured += OnHotkeyCaptured;
        _hotkeyErrorPanel = CreateErrorRow(out _hotkeyErrorLabel, out _hotkeyRetryButton, OnHotkeyRetry);

        _autostartCheck = new CheckBox
        {
            Name = "AutostartCheckBox",
            Text = "Start stt when I sign in",
            AutoSize = true,
        };
        _autostartCheck.CheckedChanged += OnAutostartChanged;
        _autostartErrorPanel = CreateErrorRow(out _autostartErrorLabel, out _autostartRetryButton, OnAutostartRetry);

        _silenceNumeric = new NumericUpDown
        {
            Name = "SilenceTimeoutNumeric",
            DecimalPlaces = 1,
            Minimum = (decimal)SettingsPresenter.MinSilenceTimeoutSeconds,
            Maximum = (decimal)SettingsPresenter.MaxSilenceTimeoutSeconds,
            Increment = (decimal)SettingsPresenter.SilenceTimeoutStep,
            Width = 110,
        };
        _silenceNumeric.ValueChanged += OnSilenceTimeoutChanged;
        _silenceReadoutLabel = new Label { Name = "SilenceTimeoutReadout", AutoSize = true, Margin = new Padding(8, 6, 0, 0) };
        _silenceErrorPanel = CreateErrorRow(out _silenceErrorLabel, out _silenceRetryButton, OnSilenceTimeoutRetry);

        _resetButton = new Button
        {
            Name = "ResetGeneralButton",
            Text = "Reset General settings",
            AutoSize = true,
        };
        _resetButton.Click += OnResetClicked;

        _vocabularyBox = new TextBox
        {
            Name = "VocabularyEditor",
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            MinimumSize = new Size(400, 260),
            Font = new Font("Consolas", 10f),
        };
        _vocabularyBox.TextChanged += OnVocabularyTextChanged;
        _vocabularyStatsLabel = new Label { Name = "VocabularyStatsLabel", AutoSize = true };
        _vocabularyWarningLabel = new Label
        {
            Name = "VocabularyWarningLabel",
            AutoSize = true,
            ForeColor = Color.DarkOrange,
            Visible = false,
        };
        _vocabularyErrorPanel = CreateErrorRow(out _vocabularyErrorLabel, out _vocabularyRetryButton, OnVocabularyRetry);

        _setupBanner = new Label
        {
            Name = "SetupBannerLabel",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            BackColor = Color.LightGoldenrodYellow,
            Visible = false,
        };

        BuildLayout();

        FormClosing += OnFormClosing;
        FormClosed += OnFormClosed;
        _presenter.StateChanged += OnPresenterStateChanged;
        if (_models is not null)
        {
            _models.StateChanged += OnModelsStateChanged;
            _models.DownloadProgressChanged += OnModelsDownloadProgressChanged;
        }
        SyncFromPresenter();
        SyncFromModels();
    }

    public event Action? WindowClosed;

    /// <summary>Host panel for the Models tab content.</summary>
    public Panel ModelsHost { get; private set; } = null!;

    /// <summary>Host panel for the Diagnostics tab content.</summary>
    public Panel DiagnosticsHost { get; private set; } = null!;

    public void ShowAndActivate()
    {
        if (IsDisposed)
            return;

        if (_owner is not null && !_owner.IsDisposed && _owner.IsHandleCreated)
            Owner = _owner;

        if (!Visible)
        {
            if (Owner is not null)
                Show(Owner);
            else
                Show();
        }

        BringToFrontAndActivate();
    }

    public void ActivateExisting()
    {
        if (IsDisposed)
            return;

        if (!Visible)
        {
            ShowAndActivate();
            return;
        }

        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        BringToFrontAndActivate();
    }

    private void BringToFrontAndActivate()
    {
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new TabControl { Name = "SettingsTabs", Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildVocabularyTab());
        tabs.TabPages.Add(BuildModelsTab());
        tabs.TabPages.Add(BuildDiagnosticsTab());

        root.Controls.Add(_setupBanner, 0, 0);
        root.Controls.Add(tabs, 0, 1);
        Controls.Add(root);
    }

    private TabPage BuildGeneralTab()
    {
        var page = new TabPage("General") { Padding = new Padding(12) };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            AutoScroll = true,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hotkeyLabel = new Label { Text = "Toggle hotkey", AutoSize = true, Anchor = AnchorStyles.Left };
        layout.Controls.Add(hotkeyLabel, 0, 0);
        layout.Controls.Add(_hotkeyBox, 1, 0);
        AddErrorRow(layout, _hotkeyErrorPanel, 1);

        var autostartLabel = new Label { Text = "Autostart", AutoSize = true, Anchor = AnchorStyles.Left };
        layout.Controls.Add(autostartLabel, 0, 2);
        layout.Controls.Add(_autostartCheck, 1, 2);
        AddErrorRow(layout, _autostartErrorPanel, 3);

        var silenceLabel = new Label { Text = "Silence rule timeout", AutoSize = true, Anchor = AnchorStyles.Left };
        var silencePanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        silencePanel.Controls.Add(_silenceNumeric);
        silencePanel.Controls.Add(_silenceReadoutLabel);
        layout.Controls.Add(silenceLabel, 0, 4);
        layout.Controls.Add(silencePanel, 1, 4);
        AddErrorRow(layout, _silenceErrorPanel, 5);

        var resetPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 12, 0, 0),
        };
        resetPanel.Controls.Add(_resetButton);
        resetPanel.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(400, 0),
            Margin = new Padding(8, 8, 0, 0),
            Text = "Resets hotkey, autostart, and silence timeout only. Vocabulary and Transcription Model settings are not changed.",
            ForeColor = SystemColors.GrayText,
        });
        layout.Controls.Add(resetPanel, 0, 6);
        layout.SetColumnSpan(resetPanel, 2);

        return page.WithControl(layout);
    }

    private TabPage BuildVocabularyTab()
    {
        var page = new TabPage("Vocabulary") { Padding = new Padding(12) };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(_vocabularyStatsLabel, 0, 0);
        layout.Controls.Add(_vocabularyWarningLabel, 0, 1);
        layout.Controls.Add(_vocabularyBox, 0, 2);
        layout.Controls.Add(_vocabularyErrorPanel, 0, 3);

        return page.WithControl(layout);
    }

    private TabPage BuildScrollableTab(
        string title,
        string hostName,
        string placeholderName,
        string placeholderText,
        out Panel host,
        out TableLayoutPanel? content)
    {
        var page = new TabPage(title) { Padding = new Padding(12) };
        host = new Panel { Name = hostName, Dock = DockStyle.Fill };

        if (_models is null)
        {
            host.Controls.Add(new Label
            {
                Name = placeholderName,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = SystemColors.GrayText,
                Text = placeholderText,
            });
            page.Controls.Add(host);
            content = null;
            return page;
        }

        var scroll = new Panel
        {
            Name = title + "Scroll",
            Dock = DockStyle.Fill,
            AutoScroll = true,
        };
        content = new TableLayoutPanel
        {
            Name = title + "Layout",
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(4),
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        scroll.Controls.Add(content);
        host.Controls.Add(scroll);
        page.Controls.Add(host);
        return page;
    }

    private static Label CreateValueLabel(string name) => new()
    {
        Name = name,
        AutoSize = true,
        Margin = new Padding(0, 1, 0, 1),
        MaximumSize = new Size(760, 0),
    };

    private static Label CreateErrorLabel(string name) => new()
    {
        Name = name,
        AutoSize = true,
        ForeColor = Color.Firebrick,
        Visible = false,
        MaximumSize = new Size(760, 0),
        Margin = new Padding(0, 2, 0, 4),
    };

    private static Label CreateSectionHeader(string text) => new()
    {
        AutoSize = true,
        Text = text,
        Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold),
        Margin = new Padding(0, 10, 0, 4),
    };

    private static void AddSectionHeader(TableLayoutPanel layout, string text) =>
        layout.Controls.Add(CreateSectionHeader(text));

    private static void AddErrorRow(TableLayoutPanel layout, Control panel, int row)
    {
        layout.Controls.Add(panel, 0, row);
        layout.SetColumnSpan(panel, 2);
    }

    private static FlowLayoutPanel CreateErrorRow(out Label label, out Button retry, EventHandler onRetry)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 2, 0, 6),
            Visible = false,
        };
        label = new Label
        {
            AutoSize = true,
            ForeColor = Color.Firebrick,
            MaximumSize = new Size(540, 0),
            Margin = new Padding(0, 4, 8, 0),
            Visible = false,
        };
        retry = new Button
        {
            Text = "Retry",
            AutoSize = true,
            Visible = false,
            Margin = new Padding(0),
        };
        retry.Click += onRetry;
        panel.Controls.Add(label);
        panel.Controls.Add(retry);
        return panel;
    }

    private void OnPresenterStateChanged()
    {
        if (IsDisposed)
            return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(SyncFromPresenter);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }

            return;
        }

        SyncFromPresenter();
    }

    private void SyncFromPresenter()
    {
        if (IsDisposed)
            return;

        _syncing = true;
        try
        {
            var p = _presenter;

            _hotkeyBox.Text = p.HotkeyText;
            UpdateErrorRow(_hotkeyErrorPanel, _hotkeyErrorLabel, _hotkeyRetryButton, p.HotkeyError, p.CanRetryHotkey);

            if (_autostartCheck.Checked != p.Autostart)
                _autostartCheck.Checked = p.Autostart;
            UpdateErrorRow(_autostartErrorPanel, _autostartErrorLabel, _autostartRetryButton, p.AutostartError, p.CanRetryAutostart);

            var silenceValue = (decimal)Math.Clamp(
                p.SilenceTimeoutSeconds,
                SettingsPresenter.MinSilenceTimeoutSeconds,
                SettingsPresenter.MaxSilenceTimeoutSeconds);
            if (_silenceNumeric.Value != silenceValue)
                _silenceNumeric.Value = silenceValue;
            _silenceReadoutLabel.Text = p.SilenceTimeoutDisplay;
            UpdateErrorRow(_silenceErrorPanel, _silenceErrorLabel, _silenceRetryButton, p.SilenceTimeoutError, p.CanRetrySilenceTimeout);

            if (!string.Equals(_vocabularyBox.Text, p.VocabularyText, StringComparison.Ordinal))
                _vocabularyBox.Text = p.VocabularyText;
            _vocabularyStatsLabel.Text = $"{p.VocabularyTermCount} terms — {p.VocabularyCharacterCount} characters";
            var warning = p.VocabularyWarning;
            _vocabularyWarningLabel.Visible = warning is not null;
            _vocabularyWarningLabel.Text = warning ?? string.Empty;
            UpdateErrorRow(_vocabularyErrorPanel, _vocabularyErrorLabel, _vocabularyRetryButton, p.VocabularyError, p.CanRetryVocabulary);

            _setupBanner.Visible = p.SetupState.IsBlocked;
            _setupBanner.Text = p.SetupMessage ?? string.Empty;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void UpdateErrorRow(
        FlowLayoutPanel panel,
        Label label,
        Button retry,
        string? error,
        bool canRetry)
    {
        var hasError = !string.IsNullOrEmpty(error);
        panel.Visible = hasError;
        label.Visible = hasError;
        label.Text = error ?? string.Empty;
        retry.Visible = hasError && canRetry;
    }

    private void OnHotkeyCaptured(string gesture)
    {
        _presenter.SetHotkey(gesture);
        SyncFromPresenter();
    }

    private void OnHotkeyRetry(object? sender, EventArgs e)
    {
        _presenter.RetryHotkey();
        SyncFromPresenter();
    }

    private void OnAutostartChanged(object? sender, EventArgs e)
    {
        if (_syncing)
            return;
        _presenter.SetAutostart(_autostartCheck.Checked);
        SyncFromPresenter();
    }

    private void OnAutostartRetry(object? sender, EventArgs e)
    {
        _presenter.RetryAutostart();
        SyncFromPresenter();
    }

    private void OnSilenceTimeoutChanged(object? sender, EventArgs e)
    {
        if (_syncing)
            return;
        _presenter.SetSilenceTimeoutSeconds((double)_silenceNumeric.Value);
        SyncFromPresenter();
    }

    private void OnSilenceTimeoutRetry(object? sender, EventArgs e)
    {
        _presenter.RetrySilenceTimeout();
        SyncFromPresenter();
    }

    private void OnResetClicked(object? sender, EventArgs e)
    {
        _presenter.ResetGeneral();
        SyncFromPresenter();
    }

    private void OnVocabularyTextChanged(object? sender, EventArgs e)
    {
        if (_syncing)
            return;
        _presenter.UpdateVocabularyText(_vocabularyBox.Text);
        SyncFromPresenter();
    }

    private void OnVocabularyRetry(object? sender, EventArgs e)
    {
        _presenter.RetryVocabulary();
        SyncFromPresenter();
    }


    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        // Owner close is orchestrated by MainFormCloseCoordinator: it runs the guard once and
        // re-closes the owner only after approval. Cancelling here would leave the owner's
        // FormClosing cancelled after the Settings Window has already closed itself.
        if (_closingApproved ||
            e.CloseReason is CloseReason.WindowsShutDown
                or CloseReason.ApplicationExitCall
                or CloseReason.FormOwnerClosing
                or CloseReason.TaskManagerClosing)
        {
            return;
        }

        e.Cancel = true;
        if (_closeInProgress)
            return;

        _closeInProgress = true;
        try
        {
            var allowClose = await _presenter.TryCloseAsync();
            if (!allowClose || IsDisposed)
                return;

            _closingApproved = true;
            Close();
        }
        finally
        {
            _closeInProgress = false;
        }
    }

    public void CloseWithoutGuard()
    {
        if (IsDisposed)
            return;

        _closingApproved = true;
        Close();
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs e)
    {
        _presenter.StateChanged -= OnPresenterStateChanged;
        if (_models is not null)
        {
            _models.StateChanged -= OnModelsStateChanged;
            _models.DownloadProgressChanged -= OnModelsDownloadProgressChanged;
        }
        WindowClosed?.Invoke();
    }

    private bool ShowConfirm(string message)
    {
        var result = MessageBox.Show(
            this,
            message,
            "stt Settings",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        return result == DialogResult.Yes;
    }

    private ConfigConflictDecision ShowConflictPrompt(ConfigConflict conflict)
    {
        using var dialog = new ConfigConflictDialog(conflict);
        dialog.ShowDialog(this);
        return dialog.Decision;
    }

    private sealed class ConfigConflictDialog : Form
    {
        public ConfigConflictDialog(ConfigConflict conflict)
        {
            AppIcon.Apply(this);
            Text = "config.json changed";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(500, 230);

            var fieldName = ConfigFields.Name(conflict.Field);
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(14),
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var message = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Text =
                    $"config.json key '{fieldName}' changed outside the Settings Window.\n\n" +
                    $"Loaded value: {conflict.LoadedValue ?? "(missing)"}\n" +
                    $"Current file value: {conflict.CurrentValue ?? "(missing)"}\n\n" +
                    "Reload: keep the external value and discard your edit.\n" +
                    "Overwrite: replace the external value with your edit.\n" +
                    "Cancel: keep the external value and do not save.",
            };

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                WrapContents = false,
            };

            var cancel = new Button { Text = "Cancel", AutoSize = true };
            cancel.Click += (_, _) =>
            {
                Decision = ConfigConflictDecision.Cancel;
                DialogResult = DialogResult.Cancel;
                Close();
            };
            var overwrite = new Button { Text = "Overwrite", AutoSize = true };
            overwrite.Click += (_, _) =>
            {
                Decision = ConfigConflictDecision.Overwrite;
                DialogResult = DialogResult.OK;
                Close();
            };
            var reload = new Button { Text = "Reload", AutoSize = true };
            reload.Click += (_, _) =>
            {
                Decision = ConfigConflictDecision.Reload;
                DialogResult = DialogResult.OK;
                Close();
            };

            buttons.Controls.Add(cancel);
            buttons.Controls.Add(overwrite);
            buttons.Controls.Add(reload);
            layout.Controls.Add(message, 0, 0);
            layout.Controls.Add(buttons, 0, 1);
            Controls.Add(layout);
            CancelButton = cancel;
            AcceptButton = cancel;
        }

        public ConfigConflictDecision Decision { get; private set; } = ConfigConflictDecision.Cancel;
    }
}

internal static class TabPageExtensions
{
    public static TabPage WithControl(this TabPage page, Control control)
    {
        page.Controls.Add(control);
        return page;
    }
}
