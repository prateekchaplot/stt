using Stt.Config;

namespace Stt.Settings;

/// <summary>
/// Modeless Settings Window shell with General, Vocabulary, and Models &amp; Diagnostics tabs.
/// Controls are thin bindings over SettingsPresenter; no Save/Cancel buttons.
/// </summary>
public sealed class SettingsForm : Form, ISettingsWindow
{
    private readonly SettingsPresenter _presenter;
    private readonly ModelsDiagnosticsPresenter? _models;
    private readonly Form? _owner;
    private bool _syncing;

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

    // Models & Diagnostics controls (created only when a models presenter is supplied).
    private Label _modelsGpuLabel = null!;
    private Label _modelsVramLabel = null!;
    private Label _modelsFreeDiskLabel = null!;
    private Label _modelsRuntimeLabel = null!;
    private Label _modelsVersionLabel = null!;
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
    private Label _modelsDeleteErrorLabel = null!;
    private Label _modelsStatusLabel = null!;
    private Label _modelsShellErrorLabel = null!;
    private Button _modelsOpenDataButton = null!;
    private Button _modelsOpenLogsButton = null!;
    private TextBox _modelsNoticesBox = null!;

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
        ShowIcon = false;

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
            _models.StateChanged += OnModelsStateChanged;
        SyncFromPresenter();
        SyncFromModels();
    }

    public event Action? WindowClosed;

    /// <summary>Host panel for the Models &amp; Diagnostics tab content (ticket 06).</summary>
    public Panel ModelsDiagnosticsHost { get; private set; } = null!;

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
        tabs.TabPages.Add(BuildModelsDiagnosticsTab());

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
            Text = "Resets hotkey, autostart, and silence timeout only. Vocabulary and models are not changed.",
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

    private TabPage BuildModelsDiagnosticsTab()
    {
        var page = new TabPage("Models & Diagnostics") { Padding = new Padding(12) };
        ModelsDiagnosticsHost = new Panel { Name = "ModelsDiagnosticsHost", Dock = DockStyle.Fill };

        if (_models is null)
        {
            ModelsDiagnosticsHost.Controls.Add(new Label
            {
                Name = "ModelsDiagnosticsPlaceholder",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = SystemColors.GrayText,
                Text =
                    "Models & Diagnostics\n\n" +
                    "Hardware/runtime status, Transcription Model downloads, installed models, " +
                    "app version, license notices, and data/log folders.",
            });
            page.Controls.Add(ModelsDiagnosticsHost);
            return page;
        }

        var scroll = new Panel
        {
            Name = "ModelsDiagnosticsScroll",
            Dock = DockStyle.Fill,
            AutoScroll = true,
        };
        var content = new TableLayoutPanel
        {
            Name = "ModelsDiagnosticsLayout",
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(4),
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _modelsGpuLabel = CreateValueLabel("ModelsGpuLabel");
        _modelsVramLabel = CreateValueLabel("ModelsVramLabel");
        _modelsFreeDiskLabel = CreateValueLabel("ModelsFreeDiskLabel");
        _modelsRuntimeLabel = CreateValueLabel("ModelsRuntimeLabel");
        _modelsVersionLabel = CreateValueLabel("ModelsVersionLabel");
        _modelsActiveModelLabel = CreateValueLabel("ModelsActiveModelLabel");
        _modelsGuidanceBox = new TextBox
        {
            Name = "ModelsGuidanceTextBox",
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Height = 74,
            BackColor = SystemColors.ControlLightLight,
        };
        _modelsCopyGuidanceButton = new Button
        {
            Name = "ModelsCopyGuidanceButton",
            Text = "Copy guidance",
            AutoSize = true,
        };
        _modelsCopyGuidanceButton.Click += (_, _) =>
        {
            _models?.CopyGuidance();
            SyncFromModels();
        };
        _modelsGuidancePanel = new FlowLayoutPanel
        {
            Name = "ModelsGuidancePanel",
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 8),
        };
        _modelsGuidancePanel.Controls.Add(_modelsGuidanceBox);
        _modelsGuidancePanel.Controls.Add(_modelsCopyGuidanceButton);
        _modelsGuidanceBox.Width = 720;

        _modelsRestartRequiredLabel = new Label
        {
            Name = "ModelsRestartRequiredLabel",
            AutoSize = true,
            ForeColor = Color.DarkOrange,
            Font = new Font(Font, FontStyle.Bold),
            Visible = false,
            Margin = new Padding(0, 4, 0, 4),
        };
        _modelsRestartButton = new Button
        {
            Name = "ModelsRestartButton",
            Text = "Restart stt",
            AutoSize = true,
        };
        _modelsRestartButton.Click += OnModelsRestartClicked;
        _modelsRestartErrorLabel = CreateErrorLabel("ModelsRestartErrorLabel");

        _modelsDownloadProgressBar = new ProgressBar
        {
            Name = "ModelsDownloadProgressBar",
            Minimum = 0,
            Maximum = 1000,
            Width = 320,
            Height = 18,
            Visible = false,
        };
        _modelsDownloadProgressLabel = CreateValueLabel("ModelsDownloadProgressLabel");
        _modelsCancelDownloadButton = new Button
        {
            Name = "ModelsCancelDownloadButton",
            Text = "Cancel download",
            AutoSize = true,
            Visible = false,
        };
        _modelsCancelDownloadButton.Click += (_, _) =>
        {
            _models?.CancelDownload();
            SyncFromModels();
        };
        _modelsRetryDownloadButton = new Button
        {
            Name = "ModelsRetryDownloadButton",
            Text = "Retry",
            AutoSize = true,
            Visible = false,
        };
        _modelsRetryDownloadButton.Click += OnModelsRetryDownloadClicked;
        _modelsDownloadErrorLabel = CreateErrorLabel("ModelsDownloadErrorLabel");
        _modelsActivationErrorLabel = CreateErrorLabel("ModelsActivationErrorLabel");
        _modelsDeleteErrorLabel = CreateErrorLabel("ModelsDeleteErrorLabel");
        _modelsStatusLabel = new Label
        {
            Name = "ModelsStatusLabel",
            AutoSize = true,
            ForeColor = Color.ForestGreen,
            Visible = false,
        };
        _modelsVadLabel = CreateValueLabel("ModelsVadLabel");
        _modelsVadRepairMessageLabel = CreateValueLabel("ModelsVadRepairMessageLabel");
        _modelsRepairVadButton = new Button
        {
            Name = "ModelsRepairVadButton",
            Text = "Repair Silero VAD",
            AutoSize = true,
            Visible = false,
        };
        _modelsRepairVadButton.Click += OnModelsRepairVadClicked;

        // Hardware / diagnostics section.
        AddSectionHeader(content, "Hardware and runtime");
        content.Controls.Add(_modelsGpuLabel);
        content.Controls.Add(_modelsVramLabel);
        content.Controls.Add(_modelsFreeDiskLabel);
        content.Controls.Add(_modelsRuntimeLabel);
        content.Controls.Add(_modelsVersionLabel);
        content.Controls.Add(_modelsActiveModelLabel);
        content.Controls.Add(_modelsGuidancePanel);
        content.Controls.Add(_modelsRestartRequiredLabel);
        content.Controls.Add(_modelsRestartButton);
        content.Controls.Add(_modelsRestartErrorLabel);

        AddSectionHeader(content, "Transcription Model catalog");
        _modelsCatalogFlow = new FlowLayoutPanel
        {
            Name = "ModelsCatalogFlow",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 8),
        };
        content.Controls.Add(_modelsCatalogFlow);
        var progressRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 4),
        };
        progressRow.Controls.Add(_modelsDownloadProgressBar);
        progressRow.Controls.Add(_modelsDownloadProgressLabel);
        progressRow.Controls.Add(_modelsCancelDownloadButton);
        progressRow.Controls.Add(_modelsRetryDownloadButton);
        content.Controls.Add(progressRow);
        content.Controls.Add(_modelsDownloadErrorLabel);

        AddSectionHeader(content, "Installed Transcription Models");
        _modelsInstalledFlow = new FlowLayoutPanel
        {
            Name = "ModelsInstalledFlow",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 8),
        };
        content.Controls.Add(_modelsInstalledFlow);
        content.Controls.Add(_modelsVadLabel);
        content.Controls.Add(_modelsVadRepairMessageLabel);
        content.Controls.Add(_modelsRepairVadButton);
        content.Controls.Add(_modelsActivationErrorLabel);
        content.Controls.Add(_modelsDeleteErrorLabel);
        var restartRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        restartRow.Controls.Add(_modelsStatusLabel);
        content.Controls.Add(restartRow);

        AddSectionHeader(content, "Diagnostics and notices");
        var folderRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 4),
        };
        _modelsOpenDataButton = new Button
        {
            Name = "ModelsOpenDataFolderButton",
            Text = "Open data folder",
            AutoSize = true,
        };
        _modelsOpenDataButton.Click += (_, _) =>
        {
            _models.OpenDataFolder();
            SyncFromModels();
        };
        _modelsOpenLogsButton = new Button
        {
            Name = "ModelsOpenLogsFolderButton",
            Text = "Open logs folder",
            AutoSize = true,
        };
        _modelsOpenLogsButton.Click += (_, _) =>
        {
            _models.OpenLogsFolder();
            SyncFromModels();
        };
        folderRow.Controls.Add(_modelsOpenDataButton);
        folderRow.Controls.Add(_modelsOpenLogsButton);
        content.Controls.Add(folderRow);
        _modelsShellErrorLabel = CreateErrorLabel("ModelsShellErrorLabel");
        content.Controls.Add(_modelsShellErrorLabel);
        content.Controls.Add(new Label
        {
            Name = "ModelsNoticesHeaderLabel",
            AutoSize = true,
            Text = "THIRD-PARTY-NOTICES",
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 8, 0, 2),
        });
        _modelsNoticesBox = new TextBox
        {
            Name = "ModelsNoticesTextBox",
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            Height = 230,
            Font = new Font("Consolas", 9f),
            BackColor = SystemColors.ControlLightLight,
        };
        content.Controls.Add(_modelsNoticesBox);

        scroll.Controls.Add(content);
        ModelsDiagnosticsHost.Controls.Add(scroll);
        page.Controls.Add(ModelsDiagnosticsHost);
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

    private void OnModelsStateChanged()
    {
        if (IsDisposed || _models is null)
            return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(SyncFromModels);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }

            return;
        }

        SyncFromModels();
    }

    private void SyncFromModels()
    {
        if (IsDisposed || _models is null || _modelsGuidanceBox is null)
            return;

        var m = _models;
            _modelsGpuLabel.Text = "NVIDIA GPU: " + m.GpuNameText;
            _modelsVramLabel.Text = "Total VRAM: " + m.VramText;
            _modelsFreeDiskLabel.Text = "Disk: " + m.FreeDiskText;
            _modelsRuntimeLabel.Text = "Runtime: " + m.RuntimeStatusText;
            _modelsVersionLabel.Text = "stt version: " + m.AppVersionText;
            _modelsActiveModelLabel.Text = "Active Transcription Model: " + m.ActiveModelText;

            _modelsGuidancePanel.Visible = m.HasGuidance;
            if (!string.Equals(_modelsGuidanceBox.Text, m.GuidanceText ?? string.Empty, StringComparison.Ordinal))
                _modelsGuidanceBox.Text = m.GuidanceText ?? string.Empty;

            _modelsRestartRequiredLabel.Visible = m.RestartRequired;
            _modelsRestartRequiredLabel.Text = m.RestartRequiredMessage ?? string.Empty;
            _modelsRestartButton.Enabled = m.CanRestart;
            UpdateLabel(_modelsRestartErrorLabel, m.RestartError);

            _modelsDownloadProgressBar.Visible = m.IsDownloadActive;
            _modelsDownloadProgressBar.Value = Math.Clamp((int)Math.Round(m.DownloadProgress * 1000), 0, 1000);
            _modelsDownloadProgressLabel.Visible = m.IsDownloadActive;
            _modelsDownloadProgressLabel.Text = m.DownloadProgressText;
            _modelsCancelDownloadButton.Visible = m.IsDownloadActive;
            _modelsCancelDownloadButton.Enabled = m.IsDownloadActive;
            _modelsRetryDownloadButton.Visible = m.CanRetryDownload;
            _modelsRetryDownloadButton.Enabled = m.CanRetryDownload;
            UpdateLabel(_modelsDownloadErrorLabel, m.DownloadError);

            RebuildCatalogCards(m);
            RebuildInstalledRows(m);

            _modelsVadLabel.Text = m.SileroVadStatusText;
            _modelsVadRepairMessageLabel.Visible = !string.IsNullOrEmpty(m.VadRepairMessage);
            _modelsVadRepairMessageLabel.Text = m.VadRepairMessage ?? string.Empty;
            _modelsRepairVadButton.Visible = m.CanRepairVad;
            _modelsRepairVadButton.Enabled = m.CanRepairVad;
            UpdateLabel(_modelsActivationErrorLabel, m.ActivationError);
            UpdateLabel(_modelsDeleteErrorLabel, m.DeleteError);
            UpdateLabel(_modelsStatusLabel, m.StatusMessage);
            _modelsStatusLabel.ForeColor = Color.ForestGreen;
            UpdateLabel(_modelsShellErrorLabel, m.ShellError);

            var notices = m.NoticesText;
            if (!string.Equals(_modelsNoticesBox.Text, notices, StringComparison.Ordinal))
                _modelsNoticesBox.Text = notices;
    }

    private static void UpdateLabel(Label label, string? text)
    {
        label.Visible = !string.IsNullOrEmpty(text);
        label.Text = text ?? string.Empty;
    }

    private void RebuildCatalogCards(ModelsDiagnosticsPresenter m)
    {
        _modelsCatalogFlow.SuspendLayout();
        try
        {
            ClearControls(_modelsCatalogFlow);
            foreach (var item in m.CatalogItems)
            {
                var card = new TableLayoutPanel
                {
                    Name = "ModelsCatalogCard_" + item.Id,
                    AutoSize = true,
                    ColumnCount = 1,
                    Width = 720,
                    Margin = new Padding(0, 4, 0, 4),
                    Padding = new Padding(8),
                    BackColor = Color.WhiteSmoke,
                    BorderStyle = BorderStyle.FixedSingle,
                };
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    Text = item.IsRecommended ? $"{item.DisplayName} — Recommended" : item.DisplayName,
                    Font = new Font(Font, FontStyle.Bold),
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    Text = $"Size: {item.SizeText} ({item.ExactBytesText})",
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.VramText,
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.ReferenceText,
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    Text = "Accuracy: " + item.AccuracyText,
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.DisabledReason is null
                        ? "Status: " + item.StatusText
                        : $"Status: {item.StatusText} — {item.DisabledReason}",
                });

                var download = new Button
                {
                    Name = "ModelsDownloadButton_" + item.Id,
                    Text = item.DownloadButtonText,
                    AutoSize = true,
                    Enabled = item.CanDownload,
                    Tag = item.Id,
                    Margin = new Padding(0, 4, 0, 0),
                };
                download.Click += OnModelsDownloadClicked;
                card.Controls.Add(download);
                if (item.IsDownloading)
                {
                    var cancel = new Button
                    {
                        Name = "ModelsCancelCardButton_" + item.Id,
                        Text = "Cancel",
                        AutoSize = true,
                        Tag = item.Id,
                    };
                    cancel.Click += (_, _) =>
                    {
                        _models?.CancelDownload();
                        SyncFromModels();
                    };
                    card.Controls.Add(cancel);
                }

                _modelsCatalogFlow.Controls.Add(card);
            }
        }
        finally
        {
            _modelsCatalogFlow.ResumeLayout();
        }
    }

    private void RebuildInstalledRows(ModelsDiagnosticsPresenter m)
    {
        _modelsInstalledFlow.SuspendLayout();
        try
        {
            ClearControls(_modelsInstalledFlow);
            foreach (var item in m.InstalledModels)
            {
                if (item.State == Stt.Models.InstalledModelState.Missing && !item.IsActive)
                    continue;

                var row = new FlowLayoutPanel
                {
                    Name = "ModelsInstalledRow_" + item.Id,
                    AutoSize = true,
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = false,
                    Width = 720,
                    Margin = new Padding(0, 2, 0, 2),
                };
                row.Controls.Add(new Label
                {
                    AutoSize = true,
                    Margin = new Padding(0, 6, 10, 0),
                    Text = $"{item.DisplayName} — {item.StateText} — {item.SizeText}",
                });

                var use = new Button
                {
                    Name = "ModelsUseButton_" + item.Id,
                    Text = item.IsActive ? "Active" : "Use",
                    AutoSize = true,
                    Enabled = item.CanActivate,
                    Tag = item.Id,
                };
                use.Click += OnModelsActivateClicked;
                row.Controls.Add(use);

                var delete = new Button
                {
                    Name = "ModelsDeleteButton_" + item.Id,
                    Text = item.IsActive ? "Delete (active)" : "Delete",
                    AutoSize = true,
                    Enabled = item.CanDelete,
                    Tag = item.Id,
                };
                delete.Click += OnModelsDeleteClicked;
                row.Controls.Add(delete);

                _modelsInstalledFlow.Controls.Add(row);
            }
        }
        finally
        {
            _modelsInstalledFlow.ResumeLayout();
        }
    }

    private static void ClearControls(Control parent)
    {
        var old = parent.Controls.Cast<Control>().ToArray();
        parent.Controls.Clear();
        foreach (var control in old)
            control.Dispose();
    }

    private async void OnModelsDownloadClicked(object? sender, EventArgs e)
    {
        if (_models is null || sender is not Button { Tag: string id })
            return;

        try
        {
            await _models.DownloadAsync(id);
        }
        finally
        {
            SyncFromModels();
        }
    }

    private async void OnModelsRetryDownloadClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        try
        {
            await _models.RetryDownloadAsync();
        }
        finally
        {
            SyncFromModels();
        }
    }

    private async void OnModelsRepairVadClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        try
        {
            await _models.RepairVadAsync();
        }
        finally
        {
            SyncFromModels();
        }
    }

    private void OnModelsActivateClicked(object? sender, EventArgs e)
    {
        if (_models is null || sender is not Button { Tag: string id })
            return;

        _models.ActivateModel(id);
        SyncFromModels();
    }

    private void OnModelsDeleteClicked(object? sender, EventArgs e)
    {
        if (_models is null || sender is not Button { Tag: string id })
            return;

        _models.DeleteModel(id);
        SyncFromModels();
    }

    private void OnModelsRestartClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        _models.RestartApp();
        SyncFromModels();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.WindowsShutDown
            or CloseReason.ApplicationExitCall
            or CloseReason.FormOwnerClosing
            or CloseReason.TaskManagerClosing)
        {
            return;
        }

        if (!_presenter.TryClose())
            e.Cancel = true;
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs e)
    {
        _presenter.StateChanged -= OnPresenterStateChanged;
        if (_models is not null)
            _models.StateChanged -= OnModelsStateChanged;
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
            Text = "config.json changed";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(500, 230);

            var fieldName = ConfigConflictFieldNames.DisplayName(conflict.Field);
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
