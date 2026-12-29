using Stt.Config;

namespace Stt.Settings;

/// <summary>
/// Models tab view binding for <see cref="SettingsForm"/>.
/// </summary>
public sealed partial class SettingsForm
{
    private TabPage BuildModelsTab()
    {
        var page = BuildScrollableTab(
            "Models",
            "ModelsHost",
            "ModelsPlaceholder",
            "Models\n\nHardware Report, Transcription Model downloads, and installed Transcription Models.",
            out var host,
            out var content);
        ModelsHost = host;
        if (content is null)
            return page;

        _modelsGpuLabel = CreateValueLabel("ModelsGpuLabel");
        _modelsVramLabel = CreateValueLabel("ModelsVramLabel");
        _modelsFreeDiskLabel = CreateValueLabel("ModelsFreeDiskLabel");
        _modelsRuntimeLabel = CreateValueLabel("ModelsRuntimeLabel");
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

        AddSectionHeader(content, "Hardware Report");
        content.Controls.Add(_modelsGpuLabel);
        content.Controls.Add(_modelsVramLabel);
        content.Controls.Add(_modelsFreeDiskLabel);
        content.Controls.Add(_modelsRuntimeLabel);
        content.Controls.Add(_modelsGuidancePanel);

        AddSectionHeader(content, "Transcription Models");
        _modelsReferenceMachineLabel = CreateValueLabel("ModelsReferenceMachineLabel");
        _modelsReferenceMachineLabel.ForeColor = SystemColors.GrayText;
        _modelsReferenceMachineLabel.Margin = new Padding(0, 0, 0, 6);
        content.Controls.Add(_modelsReferenceMachineLabel);
        content.Controls.Add(_modelsRestartRequiredLabel);
        content.Controls.Add(_modelsRestartButton);
        _modelsListFlow = new FlowLayoutPanel
        {
            Name = "ModelsListFlow",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 8),
        };
        content.Controls.Add(_modelsListFlow);

        content.Controls.Add(_modelsVadLabel);
        content.Controls.Add(_modelsVadRepairMessageLabel);
        content.Controls.Add(_modelsRepairVadButton);
        var statusRow = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
        };
        statusRow.Controls.Add(_modelsStatusLabel);
        content.Controls.Add(statusRow);

        content.Controls.Add(_modelsRestartErrorLabel);
        content.Controls.Add(_modelsActivationErrorPanel);
        content.Controls.Add(_modelsDeleteErrorPanel);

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

        _modelsGuidancePanel.Visible = m.HasGuidance;
        if (!string.Equals(_modelsGuidanceBox.Text, m.GuidanceText ?? string.Empty, StringComparison.Ordinal))
            _modelsGuidanceBox.Text = m.GuidanceText ?? string.Empty;

        _modelsRestartRequiredLabel.Visible = m.RestartRequired;
        _modelsRestartRequiredLabel.Text = m.RestartRequiredMessage ?? string.Empty;
        _modelsRestartButton.Visible = m.RestartRequired;
        _modelsRestartButton.Enabled = m.CanRestart;
        UpdateLabel(_modelsRestartErrorLabel, m.RestartError);

        var referenceMachineText = m.ReferenceMachineText;
        _modelsReferenceMachineLabel.Visible = referenceMachineText is not null;
        _modelsReferenceMachineLabel.Text = referenceMachineText ?? string.Empty;
        RebuildModelCards(m);

        _modelsVadLabel.Text = m.SileroVadStatusText;
        _modelsVadRepairMessageLabel.Visible = !string.IsNullOrEmpty(m.VadRepairMessage);
        _modelsVadRepairMessageLabel.Text = m.VadRepairMessage ?? string.Empty;
        _modelsRepairVadButton.Visible = m.CanRepairVad;
        _modelsRepairVadButton.Enabled = m.CanRepairVad;
        UpdateErrorRow(_modelsActivationErrorPanel, _modelsActivationErrorLabel, _modelsActivationRetryButton, m.ActivationError, m.CanRetryActivation);
        UpdateErrorRow(_modelsDeleteErrorPanel, _modelsDeleteErrorLabel, _modelsDeleteRetryButton, m.DeleteError, m.CanRetryDelete);
        UpdateLabel(_modelsStatusLabel, m.StatusMessage);
        _modelsStatusLabel.ForeColor = Color.ForestGreen;
        SyncDiagnosticsFrom(m);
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
        if (IsDisposed || _models is null || _modelsListFlow is null)
            return;
        var m = _models;
        var modelId = m.ActiveDownloadModelId;
        if (modelId is null)
            return;

        var progressBars = _modelsListFlow.Controls.Find("ModelsCardProgressBar_" + modelId, searchAllChildren: true);
        if (progressBars.Length > 0 && progressBars[0] is ProgressBar bar)
            bar.Value = Math.Clamp((int)Math.Round(m.DownloadProgress * 1000), 0, 1000);

        var stageLabels = _modelsListFlow.Controls.Find("ModelsCardProgressLabel_" + modelId, searchAllChildren: true);
        if (stageLabels.Length > 0 && stageLabels[0] is Label label)
            label.Text = m.DownloadProgressText;
    }

    private void RebuildModelCards(ModelsDiagnosticsPresenter m)
    {
        _modelsListFlow.SuspendLayout();
        try
        {
            ClearControls(_modelsListFlow);
            foreach (var item in m.TranscriptionModels)
            {
                var card = new TableLayoutPanel
                {
                    Name = "ModelsCard_" + item.Id,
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
                    Name = "ModelsCardSummary_" + item.Id,
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.SummaryText,
                });
                card.Controls.Add(new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.DisabledReason is null
                        ? "Status: " + item.StatusText
                        : $"Status: {item.StatusText} — {item.DisabledReason}",
                });

                if (!string.IsNullOrEmpty(item.DownloadError))
                {
                    card.Controls.Add(new Label
                    {
                        Name = "ModelsCardDownloadErrorLabel_" + item.Id,
                        AutoSize = true,
                        ForeColor = Color.Firebrick,
                        MaximumSize = new Size(690, 0),
                        Text = item.DownloadError,
                    });
                }

                if (item.IsDownloading)
                {
                    var progressRow = new FlowLayoutPanel
                    {
                        Name = "ModelsCardProgressRow_" + item.Id,
                        AutoSize = true,
                        FlowDirection = FlowDirection.LeftToRight,
                        WrapContents = true,
                        Dock = DockStyle.Fill,
                        Margin = new Padding(0, 4, 0, 0),
                    };
                    var progressBar = new ProgressBar
                    {
                        Name = "ModelsCardProgressBar_" + item.Id,
                        Minimum = 0,
                        Maximum = 1000,
                        Width = 320,
                        Height = 18,
                        Value = Math.Clamp((int)Math.Round(m.DownloadProgress * 1000), 0, 1000),
                    };
                    var stageLabel = CreateValueLabel("ModelsCardProgressLabel_" + item.Id);
                    stageLabel.Text = m.DownloadProgressText;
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
                    progressRow.Controls.Add(progressBar);
                    progressRow.Controls.Add(stageLabel);
                    progressRow.Controls.Add(cancel);
                    card.Controls.Add(progressRow);
                }
                else
                {
                    var actions = new FlowLayoutPanel
                    {
                        Name = "ModelsActions_" + item.Id,
                        AutoSize = true,
                        FlowDirection = FlowDirection.LeftToRight,
                        WrapContents = true,
                        Dock = DockStyle.Fill,
                        Margin = new Padding(0, 4, 0, 0),
                    };
                    if (item.CanRetryDownload)
                    {
                        var retry = new Button
                        {
                            Name = "ModelsRetryCardButton_" + item.Id,
                            Text = "Retry",
                            AutoSize = true,
                            Tag = item.Id,
                        };
                        retry.Click += OnModelsRetryDownloadClicked;
                        actions.Controls.Add(retry);
                    }
                    else if (item.CanDownload)
                    {
                        var download = new Button
                        {
                            Name = "ModelsDownloadButton_" + item.Id,
                            Text = item.DownloadButtonText,
                            AutoSize = true,
                            Tag = item.Id,
                        };
                        download.Click += OnModelsDownloadClicked;
                        actions.Controls.Add(download);
                    }

                    if (item.CanActivate)
                    {
                        var use = new Button
                        {
                            Name = "ModelsUseButton_" + item.Id,
                            Text = "Use",
                            AutoSize = true,
                            Tag = item.Id,
                        };
                        use.Click += OnModelsActivateClicked;
                        actions.Controls.Add(use);
                    }

                    if (item.CanDelete)
                    {
                        var delete = new Button
                        {
                            Name = "ModelsDeleteButton_" + item.Id,
                            Text = "Delete",
                            AutoSize = true,
                            Tag = item.Id,
                        };
                        delete.Click += OnModelsDeleteClicked;
                        actions.Controls.Add(delete);
                    }

                    if (actions.Controls.Count > 0)
                        card.Controls.Add(actions);
                }

                var isDetailExpanded = _expandedModelDetails.Contains(item.Id);
                var detailsToggle = new Button
                {
                    Name = "ModelsDetailsButton_" + item.Id,
                    Text = isDetailExpanded ? "Hide details" : "Details",
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    FlatAppearance = { BorderSize = 0 },
                    ForeColor = SystemColors.HotTrack,
                    Cursor = Cursors.Hand,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Margin = new Padding(0, 4, 0, 0),
                    Tag = item.Id,
                };
                var detailsPanel = new FlowLayoutPanel
                {
                    Name = "ModelsDetailsPanel_" + item.Id,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 2, 0, 0),
                    Visible = isDetailExpanded,
                };
                detailsPanel.Controls.Add(new Label
                {
                    Name = "ModelsDetailsExactSizeLabel_" + item.Id,
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = "Exact size: " + item.ExactBytesText,
                });
                detailsPanel.Controls.Add(new Label
                {
                    Name = "ModelsDetailsSha256Label_" + item.Id,
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.Sha256Text,
                });
                detailsPanel.Controls.Add(new Label
                {
                    Name = "ModelsDetailsReferenceLabel_" + item.Id,
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = item.ReferenceText,
                });
                detailsPanel.Controls.Add(new Label
                {
                    Name = "ModelsDetailsAccuracyLabel_" + item.Id,
                    AutoSize = true,
                    MaximumSize = new Size(690, 0),
                    Text = "Accuracy: " + item.AccuracyText,
                });
                detailsToggle.Click += (_, _) => ToggleModelDetails(item.Id, detailsToggle, detailsPanel);
                card.Controls.Add(detailsToggle);
                card.Controls.Add(detailsPanel);

                _modelsListFlow.Controls.Add(card);
            }
        }
        finally
        {
            _modelsListFlow.ResumeLayout();
        }
    }

    private void ToggleModelDetails(string modelId, Button toggle, Control panel)
    {
        var expanded = !_expandedModelDetails.Remove(modelId);
        if (expanded)
            _expandedModelDetails.Add(modelId);
        toggle.Text = expanded ? "Hide details" : "Details";
        panel.Visible = expanded;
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
            OnModelsStateChanged();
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
            OnModelsStateChanged();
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
            OnModelsStateChanged();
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
