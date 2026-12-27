using Stt.Config;

namespace Stt.Settings;

/// <summary>
/// Models and Diagnostics tab view binding for <see cref="SettingsForm"/>.
/// </summary>
public sealed partial class SettingsForm
{
    private TabPage BuildModelsTab()
    {
        var page = new TabPage("Models") { Padding = new Padding(12) };
        var host = new Panel { Name = "ModelsHost", Dock = DockStyle.Fill };
        ModelsHost = host;

        if (_models is null)
        {
            host.Controls.Add(new Label
            {
                Name = "ModelsPlaceholder",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = SystemColors.GrayText,
                Text =
                    "Models\n\n" +
                    "Hardware/runtime status, Transcription Model downloads, and installed Transcription Models.",
            });
            page.Controls.Add(host);
            return page;
        }

        var scroll = new Panel
        {
            Name = "ModelsScroll",
            Dock = DockStyle.Fill,
            AutoScroll = true,
        };
        var content = new TableLayoutPanel
        {
            Name = "ModelsLayout",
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
        _modelsRestartRequiredLabel = new Label
        {
            Name = "ModelsRestartRequiredLabel",
            AutoSize = true,
            ForeColor = Color.DarkOrange,
            Font = new Font(Font, FontStyle.Bold),
            Visible = false,
            Margin = new Padding(0, 8, 0, 4),
        };
        _modelsRestartButton = new Button
        {
            Name = "ModelsRestartButton",
            Text = "Restart stt",
            AutoSize = true,
        };
        _modelsRestartButton.Click += OnModelsRestartClicked;
        _modelsRestartErrorLabel = CreateErrorLabel("ModelsRestartErrorLabel");
        _modelsActivationErrorPanel = CreateErrorRow(
            out _modelsActivationErrorLabel,
            out _modelsActivationRetryButton,
            OnModelsRetryActivationClicked);
        _modelsActivationErrorPanel.Name = "ModelsActivationErrorPanel";
        _modelsDeleteErrorPanel = CreateErrorRow(
            out _modelsDeleteErrorLabel,
            out _modelsDeleteRetryButton,
            OnModelsRetryDeleteClicked);
        _modelsDeleteErrorPanel.Name = "ModelsDeleteErrorPanel";

        AddSectionHeader(content, "Hardware and runtime");
        content.Controls.Add(_modelsGpuLabel);
        content.Controls.Add(_modelsVramLabel);
        content.Controls.Add(_modelsFreeDiskLabel);
        content.Controls.Add(_modelsRuntimeLabel);
        content.Controls.Add(_modelsActiveModelLabel);
        content.Controls.Add(_modelsGuidancePanel);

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

        content.Controls.Add(_modelsRestartRequiredLabel);
        content.Controls.Add(_modelsRestartButton);
        content.Controls.Add(_modelsRestartErrorLabel);
        content.Controls.Add(_modelsActivationErrorPanel);
        content.Controls.Add(_modelsDeleteErrorPanel);
        var statusRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        statusRow.Controls.Add(_modelsStatusLabel);
        content.Controls.Add(statusRow);

        scroll.Controls.Add(content);
        host.Controls.Add(scroll);
        page.Controls.Add(host);
        return page;
    }

    private TabPage BuildDiagnosticsTab()
    {
        var page = new TabPage("Diagnostics") { Padding = new Padding(12) };
        var host = new Panel { Name = "DiagnosticsHost", Dock = DockStyle.Fill };
        DiagnosticsHost = host;

        if (_models is null)
        {
            host.Controls.Add(new Label
            {
                Name = "DiagnosticsPlaceholder",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = SystemColors.GrayText,
                Text =
                    "Diagnostics\n\n" +
                    "App version, license notices, and data/log folders.",
            });
            page.Controls.Add(host);
            return page;
        }

        var scroll = new Panel
        {
            Name = "DiagnosticsScroll",
            Dock = DockStyle.Fill,
            AutoScroll = true,
        };
        var content = new TableLayoutPanel
        {
            Name = "DiagnosticsLayout",
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(4),
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _modelsVersionLabel = CreateValueLabel("ModelsVersionLabel");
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
        var folderRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 8),
        };
        folderRow.Controls.Add(_modelsOpenDataButton);
        folderRow.Controls.Add(_modelsOpenLogsButton);
        _modelsShellErrorLabel = CreateErrorLabel("ModelsShellErrorLabel");
        var noticesHeader = new Label
        {
            Name = "ModelsNoticesHeaderLabel",
            AutoSize = true,
            Text = "THIRD-PARTY-NOTICES",
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 8, 0, 2),
        };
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

        content.Controls.Add(_modelsVersionLabel);
        content.Controls.Add(folderRow);
        content.Controls.Add(_modelsShellErrorLabel);
        content.Controls.Add(noticesHeader);
        content.Controls.Add(_modelsNoticesBox);

        scroll.Controls.Add(content);
        host.Controls.Add(scroll);
        page.Controls.Add(host);
        return page;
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

            SyncDownloadProgressFrom(m);
            RebuildCatalogCards(m);
            RebuildInstalledRows(m);

            _modelsVadLabel.Text = m.SileroVadStatusText;
            _modelsVadRepairMessageLabel.Visible = !string.IsNullOrEmpty(m.VadRepairMessage);
            _modelsVadRepairMessageLabel.Text = m.VadRepairMessage ?? string.Empty;
            _modelsRepairVadButton.Visible = m.CanRepairVad;
            _modelsRepairVadButton.Enabled = m.CanRepairVad;
            UpdateErrorRow(_modelsActivationErrorPanel, _modelsActivationErrorLabel, _modelsActivationRetryButton, m.ActivationError, m.CanRetryActivation);
            UpdateErrorRow(_modelsDeleteErrorPanel, _modelsDeleteErrorLabel, _modelsDeleteRetryButton, m.DeleteError, m.CanRetryDelete);
            UpdateLabel(_modelsStatusLabel, m.StatusMessage);
            _modelsStatusLabel.ForeColor = Color.ForestGreen;
            UpdateLabel(_modelsShellErrorLabel, m.ShellError);

            var notices = m.NoticesText;
            if (!string.Equals(_modelsNoticesBox.Text, notices, StringComparison.Ordinal))
                _modelsNoticesBox.Text = notices;
    }

    private void SyncDownloadProgressFrom(ModelsDiagnosticsPresenter m)
    {
        _modelsDownloadProgressBar.Visible = m.IsDownloadActive;
        _modelsDownloadProgressBar.Value = Math.Clamp((int)Math.Round(m.DownloadProgress * 1000), 0, 1000);
        _modelsDownloadProgressLabel.Visible = m.IsDownloadActive;
        _modelsDownloadProgressLabel.Text = m.DownloadProgressText;
        _modelsCancelDownloadButton.Visible = m.IsDownloadActive;
        _modelsCancelDownloadButton.Enabled = m.IsDownloadActive;
        _modelsRetryDownloadButton.Visible = m.CanRetryDownload;
        _modelsRetryDownloadButton.Enabled = m.CanRetryDownload;
        UpdateLabel(_modelsDownloadErrorLabel, m.DownloadError);
    }

    private static void UpdateLabel(Label label, string? text)
    {
        label.Visible = !string.IsNullOrEmpty(text);
        label.Text = text ?? string.Empty;
    }

    private void OnModelsDownloadProgressChanged()
    {
        if (IsDisposed || _models is null)
            return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(SyncDownloadProgress);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }

            return;
        }

        SyncDownloadProgress();
    }

    private void SyncDownloadProgress()
    {
        if (IsDisposed || _models is null || _modelsDownloadProgressBar is null)
            return;
        SyncDownloadProgressFrom(_models);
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
                    Text = item.IsRecommended
                        ? $"{item.DisplayName} — {item.RecommendedLabel}"
                        : item.DisplayName,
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
                    Text = item.Sha256Text,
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

    private void OnModelsRetryActivationClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        _models.RetryActivation();
        SyncFromModels();
    }

    private void OnModelsRetryDeleteClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        _models.RetryDelete();
        SyncFromModels();
    }

    private void OnModelsRestartClicked(object? sender, EventArgs e)
    {
        if (_models is null)
            return;

        _models.RestartApp();
        SyncFromModels();
    }
}
