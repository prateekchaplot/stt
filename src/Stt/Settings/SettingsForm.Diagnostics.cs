namespace Stt.Settings;

/// <summary>
/// Diagnostics tab view binding for <see cref="SettingsForm"/>.
/// </summary>
public sealed partial class SettingsForm
{
    private Label _diagnosticsVersionLabel = null!;
    private Button _diagnosticsOpenDataButton = null!;
    private Button _diagnosticsOpenLogsButton = null!;
    private Label _diagnosticsShellErrorLabel = null!;
    private TextBox _diagnosticsNoticesBox = null!;

    private TabPage BuildDiagnosticsTab()
    {
        var page = BuildScrollableTab(
            "Diagnostics",
            "DiagnosticsHost",
            "DiagnosticsPlaceholder",
            "Diagnostics\n\nApp version, license notices, and data/log folders.",
            out var host,
            out var content);
        DiagnosticsHost = host;
        if (content is null)
            return page;

        _diagnosticsVersionLabel = CreateValueLabel("DiagnosticsVersionLabel");
        _diagnosticsOpenDataButton = new Button
        {
            Name = "DiagnosticsOpenDataFolderButton",
            Text = "Open data folder",
            AutoSize = true,
        };
        _diagnosticsOpenDataButton.Click += (_, _) =>
        {
            _models!.OpenDataFolder();
            SyncFromModels();
        };
        _diagnosticsOpenLogsButton = new Button
        {
            Name = "DiagnosticsOpenLogsFolderButton",
            Text = "Open logs folder",
            AutoSize = true,
        };
        _diagnosticsOpenLogsButton.Click += (_, _) =>
        {
            _models!.OpenLogsFolder();
            SyncFromModels();
        };
        var folderRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 4),
        };
        folderRow.Controls.Add(_diagnosticsOpenDataButton);
        folderRow.Controls.Add(_diagnosticsOpenLogsButton);
        _diagnosticsShellErrorLabel = CreateErrorLabel("DiagnosticsShellErrorLabel");
        var noticesHeader = new Label
        {
            Name = "DiagnosticsNoticesHeaderLabel",
            AutoSize = true,
            Text = "THIRD-PARTY-NOTICES",
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 8, 0, 2),
        };
        _diagnosticsNoticesBox = new TextBox
        {
            Name = "DiagnosticsNoticesTextBox",
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            Height = 230,
            Font = new Font("Consolas", 9f),
            BackColor = SystemColors.ControlLightLight,
        };

        content.Controls.Add(_diagnosticsVersionLabel);
        content.Controls.Add(folderRow);
        content.Controls.Add(_diagnosticsShellErrorLabel);
        content.Controls.Add(noticesHeader);
        content.Controls.Add(_diagnosticsNoticesBox);
        return page;
    }

    private void SyncDiagnosticsFrom(ModelsDiagnosticsPresenter m)
    {
        _diagnosticsVersionLabel.Text = "Murmur version: " + m.AppVersionText;
        UpdateLabel(_diagnosticsShellErrorLabel, m.ShellError);

        var notices = m.NoticesText;
        if (!string.Equals(_diagnosticsNoticesBox.Text, notices, StringComparison.Ordinal))
            _diagnosticsNoticesBox.Text = notices;
    }
}
