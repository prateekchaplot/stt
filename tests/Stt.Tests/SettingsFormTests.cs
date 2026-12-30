using System.Drawing;
using Stt.Models;
using Stt.Sessions;
using Stt.Settings;

namespace Stt.Tests;

public sealed class SettingsFormTests
{
    [Fact]
    public void Settings_window_has_exactly_four_tabs_in_order()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var tabNames = SettingsFormTestSupport.Tabs(form)
                .TabPages
                .Cast<TabPage>()
                .Select(page => page.Text)
                .ToArray();

            Assert.Equal(new[] { "General", "Vocabulary", "Models", "Diagnostics" }, tabNames);
        });
    }

    [Fact]
    public void Settings_window_uses_murmur_branding_and_silence_rule_delay_wording()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            Assert.Equal("Murmur Settings", form.Text);
            var generalTab = SettingsFormTestSupport.Tab(form, "General");
            var generalTexts = SettingsFormTestSupport.TextsIn(generalTab);
            var autostart = SettingsFormTestSupport.Descendants(generalTab)
                .OfType<CheckBox>()
                .Single(checkBox => checkBox.Name == "AutostartCheckBox");

            Assert.Equal("Start Murmur when I sign in", autostart.Text);
            Assert.Contains("Silence rule delay", generalTexts);
            Assert.Contains(
                "Resets hotkey, autostart, and silence rule delay only. Vocabulary and Transcription Model settings are not changed.",
                generalTexts);
            Assert.DoesNotContain(generalTexts, text => text.Contains("timeout", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("silence rule delay", SettingsUiMessages.ResetConfirm, StringComparison.Ordinal);
            Assert.DoesNotContain("timeout", SettingsUiMessages.ResetConfirm, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("restart Murmur", SettingsUiMessages.HotkeyRearmFailed, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Models_tab_holds_hardware_report_and_one_unified_transcription_models_section_in_order()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            var diagnosticsTab = SettingsFormTestSupport.Tab(form, "Diagnostics");
            var modelsTexts = SettingsFormTestSupport.TextsIn(modelsTab);
            var diagnosticsTexts = SettingsFormTestSupport.TextsIn(diagnosticsTab);
            var allModelsControls = new[] { modelsTab }
                .Concat(SettingsFormTestSupport.Descendants(modelsTab))
                .ToArray();
            var sharedReference = "Reference Machine: " + ModelCatalog.Fp16Entry.Reference.Machine;

            Assert.Contains("Hardware Report", modelsTexts);
            Assert.Contains("NVIDIA GPU: NVIDIA GeForce RTX 4060 Laptop GPU", modelsTexts);
            Assert.Contains("Total VRAM: 8,188 MB total VRAM", modelsTexts);
            Assert.Contains("Disk: 200 GB free disk", modelsTexts);
            Assert.Contains("Runtime: CUDA 12 runtime available", modelsTexts);
            Assert.DoesNotContain(modelsTexts, text => text.StartsWith("Active Transcription Model:", StringComparison.Ordinal));
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsActiveModelLabel");

            Assert.Contains("Transcription Models", modelsTexts);
            Assert.DoesNotContain("Transcription Model catalog", modelsTexts);
            Assert.DoesNotContain("Installed Transcription Models", modelsTexts);
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsInstalledFlow");
            Assert.Equal(1, modelsTexts.Count(text => text.StartsWith("test-fp16", StringComparison.Ordinal)));
            Assert.Equal(1, modelsTexts.Count(text => text.StartsWith("test-q8", StringComparison.Ordinal)));

            Assert.Contains(sharedReference, modelsTexts);
            Assert.Equal(1, modelsTexts.Count(text => text.Contains("Reference Machine:", StringComparison.Ordinal)));
            Assert.Equal(1, modelsTexts.Count(text => text.Contains(ModelCatalog.Fp16Entry.Reference.Machine, StringComparison.Ordinal)));
            var referenceNote = allModelsControls.OfType<Label>().Single(label => label.Name == "ModelsReferenceMachineLabel");
            Assert.Equal(sharedReference, referenceNote.Text);
            Assert.Equal(SystemColors.GrayText, referenceNote.ForeColor);

            Assert.Empty(allModelsControls.OfType<ProgressBar>());
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsDownloadProgressBar");
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsDownloadProgressLabel");
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsCancelDownloadButton");
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsRetryDownloadButton");
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsDownloadErrorLabel");
            Assert.DoesNotContain(allModelsControls.OfType<Button>(), button => button.Text == "Cancel download");
            Assert.DoesNotContain(allModelsControls.OfType<Button>(), button => button.Visible && button.Text == "Retry");
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsRetryDownloadButton");

            Assert.Contains("Silero VAD: missing", modelsTexts);
            Assert.Contains(allModelsControls.OfType<Button>(), button => button.Text == "Repair Silero VAD");
            var restartButton = allModelsControls.OfType<Button>().Single(button => button.Text == "Restart Murmur");
            Assert.False(restartButton.Visible);

            Assert.True(
                Array.IndexOf(modelsTexts, "Hardware Report") <
                Array.IndexOf(modelsTexts, "Transcription Models"));
            Assert.True(
                Array.IndexOf(modelsTexts, "Transcription Models") <
                Array.IndexOf(modelsTexts, sharedReference));
            Assert.True(
                Array.IndexOf(modelsTexts, sharedReference) <
                Array.IndexOf(modelsTexts, modelsTexts.First(text => text.StartsWith("test-fp16", StringComparison.Ordinal))));
            Assert.True(
                Array.IndexOf(modelsTexts, "Transcription Models") <
                Array.IndexOf(modelsTexts, "Restart Murmur"));

            Assert.DoesNotContain(modelsTexts, text => text.StartsWith("Murmur version:", StringComparison.Ordinal));
            Assert.DoesNotContain("Open data folder", modelsTexts);
            Assert.DoesNotContain("Open logs folder", modelsTexts);
            Assert.DoesNotContain("THIRD-PARTY-NOTICES", modelsTexts);

            Assert.DoesNotContain("Hardware Report", diagnosticsTexts);
            Assert.DoesNotContain("Transcription Model catalog", diagnosticsTexts);
            Assert.DoesNotContain("Installed Transcription Models", diagnosticsTexts);
            Assert.DoesNotContain("Transcription Models", diagnosticsTexts);
            Assert.DoesNotContain(sharedReference, diagnosticsTexts);
            Assert.DoesNotContain("Silero VAD: missing", diagnosticsTexts);
            Assert.DoesNotContain("Restart Murmur", diagnosticsTexts);
            Assert.Empty(SettingsFormTestSupport.Descendants(diagnosticsTab).OfType<ProgressBar>());
        });
    }

    [Fact]
    public void Models_tab_mixed_reference_machine_catalog_omits_shared_note_and_labels_each_card()
    {
        var fp16 = ModelTestData.Entry(
            "test-fp16",
            "ggml-test-fp16.bin",
            "abc",
            "https://example.test/models/test-fp16.bin") with
        {
            Reference = ModelCatalog.Fp16Entry.Reference with { Machine = "Machine Alpha" },
        };
        var q8 = ModelTestData.Entry(
            "test-q8",
            "ggml-test-q8.bin",
            "q8!!",
            "https://example.test/models/test-q8.bin") with
        {
            Reference = ModelCatalog.Fp16Entry.Reference with { Machine = "Machine Beta" },
        };
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(
            catalog: ModelCatalog.FromEntries(new[] { fp16, q8 }));
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            SettingsFormTestSupport.Tabs(form).SelectedTab = SettingsFormTestSupport.Tab(form, "Models");
            form.Show();
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            var modelsTexts = SettingsFormTestSupport.TextsIn(modelsTab);
            var allControls = new[] { modelsTab }
                .Concat(SettingsFormTestSupport.Descendants(modelsTab))
                .ToArray();

            var referenceNote = allControls.OfType<Label>()
                .SingleOrDefault(label => label.Name == "ModelsReferenceMachineLabel");
            Assert.True(referenceNote is null || !referenceNote.Visible);
            Assert.DoesNotContain("Reference Machine: Machine Alpha", modelsTexts);
            Assert.DoesNotContain("Reference Machine: Machine Beta", modelsTexts);

            var fp16Card = TranscriptionModelCard(form, "test-fp16");
            var q8Card = TranscriptionModelCard(form, "test-q8");
            Assert.Contains(
                SettingsFormTestSupport.TextsIn(fp16Card),
                text => text.StartsWith("Reference Machine: Machine Alpha;", StringComparison.Ordinal));
            Assert.DoesNotContain(
                SettingsFormTestSupport.TextsIn(fp16Card),
                text => text.Contains("Machine Beta", StringComparison.Ordinal));
            Assert.Contains(
                SettingsFormTestSupport.TextsIn(q8Card),
                text => text.StartsWith("Reference Machine: Machine Beta;", StringComparison.Ordinal));
            Assert.DoesNotContain(
                SettingsFormTestSupport.TextsIn(q8Card),
                text => text.Contains("Machine Alpha", StringComparison.Ordinal));

            TranscriptionModelDetailsButton(fp16Card).PerformClick();
            TranscriptionModelDetailsButton(q8Card).PerformClick();
            Assert.Contains(
                SettingsFormTestSupport.VisibleTextsIn(fp16Card),
                text => text.StartsWith("Reference Machine: Machine Alpha;", StringComparison.Ordinal));
            Assert.Contains(
                SettingsFormTestSupport.VisibleTextsIn(q8Card),
                text => text.StartsWith("Reference Machine: Machine Beta;", StringComparison.Ordinal));

            Assert.Equal(1, modelsTexts.Count(text => text.Contains("Machine Alpha", StringComparison.Ordinal)));
            Assert.Equal(1, modelsTexts.Count(text => text.Contains("Machine Beta", StringComparison.Ordinal)));
        });
    }

    [Fact]
    public void Models_tab_cards_show_at_a_glance_summary_and_details_are_collapsed_by_default()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default);
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            SettingsFormTestSupport.Tabs(form).SelectedTab = SettingsFormTestSupport.Tab(form, "Models");
            form.Show();
            var fp16Id = ModelCatalog.Fp16Entry.Id;
            var q8Id = ModelCatalog.Q8Entry.Id;
            var fp16Card = TranscriptionModelCard(form, fp16Id);
            var q8Card = TranscriptionModelCard(form, q8Id);
            var fp16Texts = SettingsFormTestSupport.VisibleTextsIn(fp16Card);
            var q8Texts = SettingsFormTestSupport.VisibleTextsIn(q8Card);

            var summary = SettingsFormTestSupport.Descendants(fp16Card)
                .OfType<Label>()
                .Single(label => label.Name == "ModelsCardSummary_" + fp16Id);
            Assert.Contains("1.62 GB", summary.Text);
            Assert.Contains("2,994 MB peak VRAM", summary.Text);
            Assert.Contains("RTF 0.032–0.034", summary.Text);
            Assert.Contains("0.0412 content WER", summary.Text);
            Assert.DoesNotContain("1,624,555,275", summary.Text);
            Assert.DoesNotContain(ModelCatalog.Fp16Entry.Sha256, summary.Text);
            Assert.DoesNotContain("validation", summary.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(q8Texts, text => text.Contains("874.2 MB", StringComparison.Ordinal));
            Assert.Contains(q8Texts, text => text.Contains("RTF 0.032", StringComparison.Ordinal));
            Assert.Contains(q8Texts, text => text.Contains("not measured", StringComparison.Ordinal));

            Assert.Equal("Details", TranscriptionModelDetailsButton(fp16Card).Text);
            Assert.Equal("Details", TranscriptionModelDetailsButton(q8Card).Text);
            Assert.False(TranscriptionModelDetailsPanel(fp16Card).Visible);
            Assert.False(TranscriptionModelDetailsPanel(q8Card).Visible);

            Assert.DoesNotContain(fp16Texts, text => text.Contains("1,624,555,275", StringComparison.Ordinal));
            Assert.DoesNotContain(fp16Texts, text => text.Contains(ModelCatalog.Fp16Entry.Sha256, StringComparison.Ordinal));
            Assert.DoesNotContain(fp16Texts, text => text.Contains("validation acceptance corpus", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(fp16Texts, text => text.Contains("120 s clip", StringComparison.Ordinal));
            Assert.Equal("Status: Not installed", fp16Texts.Single(text => text.StartsWith("Status: ", StringComparison.Ordinal)));
        });
    }

    [Fact]
    public void Models_tab_details_toggle_reveals_evidence_for_only_that_card_and_switches_label()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default);
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            SettingsFormTestSupport.Tabs(form).SelectedTab = SettingsFormTestSupport.Tab(form, "Models");
            form.Show();
            var fp16Card = TranscriptionModelCard(form, ModelCatalog.Fp16Entry.Id);
            var q8Card = TranscriptionModelCard(form, ModelCatalog.Q8Entry.Id);
            var fp16Toggle = TranscriptionModelDetailsButton(fp16Card);
            var fp16Panel = TranscriptionModelDetailsPanel(fp16Card);
            var q8Toggle = TranscriptionModelDetailsButton(q8Card);
            var q8Panel = TranscriptionModelDetailsPanel(q8Card);

            fp16Toggle.PerformClick();

            Assert.True(fp16Panel.Visible);
            Assert.Equal("Hide details", fp16Toggle.Text);
            var expandedTexts = SettingsFormTestSupport.VisibleTextsIn(fp16Panel);
            Assert.Contains(expandedTexts, text => text.Contains("1,624,555,275 bytes", StringComparison.Ordinal));
            Assert.Contains(expandedTexts, text => text.Contains(ModelCatalog.Fp16Entry.Sha256, StringComparison.Ordinal));
            Assert.Contains(expandedTexts, text => text.Contains("corpus:", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(expandedTexts, text => text.Contains("RTF 0.032–0.034", StringComparison.Ordinal));
            Assert.Contains(expandedTexts, text => text.Contains("120 s clip", StringComparison.Ordinal));
            Assert.Contains(expandedTexts, text => text.Contains("5 s clip", StringComparison.Ordinal));
            Assert.Contains(expandedTexts, text => text.Contains("validation acceptance corpus", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(expandedTexts, text => text.Contains("Reference Machine:", StringComparison.Ordinal));

            Assert.False(q8Panel.Visible);
            Assert.Equal("Details", q8Toggle.Text);

            fp16Toggle.PerformClick();

            Assert.False(fp16Panel.Visible);
            Assert.Equal("Details", fp16Toggle.Text);
            Assert.False(q8Panel.Visible);
            Assert.Equal("Details", q8Toggle.Text);
        });
    }

    [Fact]
    public void Models_tab_cards_show_status_and_only_applicable_actions_for_each_state()
    {
        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness())
        {
            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var fp16Card = TranscriptionModelCard(form, models.Fp16.Id);
                var q8Card = TranscriptionModelCard(form, models.Q8.Id);
                Assert.Equal(new[] { "Download" }, TranscriptionModelCardButtons(fp16Card));
                Assert.Equal(new[] { "Download" }, TranscriptionModelCardButtons(q8Card));
                Assert.Contains("Status: Not installed", SettingsFormTestSupport.TextsIn(fp16Card));
            });
        }

        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness())
        {
            Directory.CreateDirectory(models.Paths.ModelsDirectory);
            File.WriteAllText(models.Q8.LocalPath(models.Paths.ModelsDirectory), "q");
            models.Models.Refresh();

            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var q8Card = TranscriptionModelCard(form, models.Q8.Id);
                Assert.Equal(new[] { "Retry download", "Delete" }, TranscriptionModelCardButtons(q8Card));
                Assert.Contains("Status: Partially downloaded", SettingsFormTestSupport.TextsIn(q8Card));
            });
        }

        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness())
        {
            models.InstallModel(models.Fp16);
            models.InstallModel(models.Q8);
            models.InstallVad();
            models.Models.Refresh();

            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var fp16Card = TranscriptionModelCard(form, models.Fp16.Id);
                var q8Card = TranscriptionModelCard(form, models.Q8.Id);
                Assert.Empty(TranscriptionModelCardButtons(fp16Card));
                Assert.Contains("Status: Active", SettingsFormTestSupport.TextsIn(fp16Card));
                Assert.Equal(new[] { "Use", "Delete" }, TranscriptionModelCardButtons(q8Card));
                Assert.Contains("Status: Installed", SettingsFormTestSupport.TextsIn(q8Card));

                var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
                var allButtons = SettingsFormTestSupport.Descendants(modelsTab)
                    .OfType<Button>()
                    .Select(button => button.Text)
                    .ToArray();
                Assert.DoesNotContain("Active", allButtons);
                Assert.DoesNotContain("Delete (active)", allButtons);
            });
        }

        var nonFittingHardware = ModelsDiagnosticsTestHarness.SupportedHardware(vramMb: 100);
        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness(hardware: nonFittingHardware))
        {
            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var fp16Card = TranscriptionModelCard(form, models.Fp16.Id);
                var q8Card = TranscriptionModelCard(form, models.Q8.Id);
                Assert.Empty(TranscriptionModelCardButtons(fp16Card));
                Assert.Empty(TranscriptionModelCardButtons(q8Card));
                Assert.Contains(
                    SettingsFormTestSupport.TextsIn(fp16Card),
                    text => text.StartsWith("Status: ", StringComparison.Ordinal) &&
                            text.Contains("Needs 2,994 MB VRAM.", StringComparison.Ordinal));
            });
        }

        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness(hardware: nonFittingHardware))
        {
            models.InstallModel(models.Fp16);
            Directory.CreateDirectory(models.Paths.ModelsDirectory);
            File.WriteAllText(models.Q8.LocalPath(models.Paths.ModelsDirectory), "q");
            models.Models.Refresh();

            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var activeCard = TranscriptionModelCard(form, models.Fp16.Id);
                var partialCard = TranscriptionModelCard(form, models.Q8.Id);
                Assert.Empty(TranscriptionModelCardButtons(activeCard));
                Assert.Equal(new[] { "Delete" }, TranscriptionModelCardButtons(partialCard));
            });
        }
    }

    [Fact]
    public void Hardware_report_guidance_and_copy_action_appear_only_when_guidance_applies()
    {
        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness())
        {
            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
                SettingsFormTestSupport.Tabs(form).SelectedTab = modelsTab;
                form.Show();
                var guidancePanel = SettingsFormTestSupport.Descendants(modelsTab)
                    .OfType<FlowLayoutPanel>()
                    .Single(panel => panel.Name == "ModelsGuidancePanel");
                Assert.False(guidancePanel.Visible);
            });
        }

        var hardware = ModelsDiagnosticsTestHarness.UnsupportedNoGpuHardware();
        using (var settings = new SettingsTestHarness())
        using (var models = new ModelsDiagnosticsTestHarness(hardware: hardware))
        {
            SettingsFormTestSupport.WithForm(settings, models, form =>
            {
                var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
                SettingsFormTestSupport.Tabs(form).SelectedTab = modelsTab;
                form.Show();
                var guidancePanel = SettingsFormTestSupport.Descendants(modelsTab)
                    .OfType<FlowLayoutPanel>()
                    .Single(panel => panel.Name == "ModelsGuidancePanel");
                var copyButton = SettingsFormTestSupport.Descendants(guidancePanel)
                    .OfType<Button>()
                    .Single(button => button.Text == "Copy guidance");
                var guidanceBox = SettingsFormTestSupport.Descendants(guidancePanel)
                    .OfType<TextBox>()
                    .Single();
                Assert.True(guidancePanel.Visible);
                Assert.Equal(hardware.Guidance, guidanceBox.Text);
                copyButton.PerformClick();
                Assert.Equal(hardware.Guidance, Assert.Single(models.Shell.ClipboardTexts));
                Assert.Contains(
                    SettingsFormTestSupport.TextsIn(modelsTab),
                    text => text.Contains("No NVIDIA GPU detected", StringComparison.Ordinal));
            });
        }
    }

    [Fact]
    public void Diagnostics_tab_holds_app_version_folder_actions_and_notices()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(appVersion: "1.1");
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var diagnosticsTab = SettingsFormTestSupport.Tab(form, "Diagnostics");
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            var diagnosticsTexts = SettingsFormTestSupport.TextsIn(diagnosticsTab);
            var modelsTexts = SettingsFormTestSupport.TextsIn(modelsTab);
            var diagnosticsControls = new[] { diagnosticsTab }
                .Concat(SettingsFormTestSupport.Descendants(diagnosticsTab))
                .ToArray();

            Assert.Contains("Murmur version: 1.1", diagnosticsTexts);
            Assert.DoesNotContain(diagnosticsTexts, text => text.Contains("1.1.0", StringComparison.Ordinal));
            var dataButton = diagnosticsControls.OfType<Button>().Single(button => button.Text == "Open data folder");
            var logsButton = diagnosticsControls.OfType<Button>().Single(button => button.Text == "Open logs folder");
            Assert.Contains("THIRD-PARTY-NOTICES", diagnosticsTexts);

            var notices = diagnosticsControls.OfType<TextBox>().Single(textBox => textBox.ReadOnly && textBox.Multiline);
            Assert.Contains("Murmur - THIRD-PARTY NOTICES", notices.Text);
            Assert.Contains("Silero VAD", notices.Text);

            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("NVIDIA GPU:", StringComparison.Ordinal));
            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("Total VRAM:", StringComparison.Ordinal));
            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("Active Transcription Model:", StringComparison.Ordinal));

            Assert.DoesNotContain(modelsTexts, text => text.StartsWith("Murmur version:", StringComparison.Ordinal));
            Assert.DoesNotContain("THIRD-PARTY-NOTICES", modelsTexts);
            Assert.DoesNotContain(
                SettingsFormTestSupport.Descendants(modelsTab).OfType<Button>(),
                button => button.Text is "Open data folder" or "Open logs folder");

            models.Shell.OnOpenFolder = _ => throw new IOException("folder denied");
            SettingsFormTestSupport.Tabs(form).SelectedTab = diagnosticsTab;
            form.Show();
            dataButton.PerformClick();
            Assert.Contains("Could not open the data folder: folder denied", SettingsFormTestSupport.TextsIn(diagnosticsTab));
            Assert.DoesNotContain("Could not open the data folder: folder denied", SettingsFormTestSupport.TextsIn(modelsTab));

            models.Shell.OnOpenFolder = null;
            logsButton.PerformClick();
            Assert.Contains(models.Paths.LogsDirectory, models.Shell.OpenedFolders);
        });
    }

    [Fact]
    public void Models_tab_shows_restart_banner_and_transcription_model_errors_after_installed_transcription_models()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        models.InstallModel(models.Fp16);
        models.InstallModel(models.Q8);
        models.InstallVad();
        models.LoadBackend();

        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var activated = models.Models.ActivateModel(models.Q8.Id);
            Assert.True(activated.RestartRequired);

            var activationFailure = models.Models.ActivateModel("unknown-model");
            Assert.Equal(ModelActivationStatus.NotInstalled, activationFailure.Status);

            var deleteFailure = models.Models.DeleteModel(models.Fp16.Id);
            Assert.Equal(ModelDeleteStatus.ActiveModelProtected, deleteFailure.Status);

            var modelsTexts = SettingsFormTestSupport.TextsIn(SettingsFormTestSupport.Tab(form, "Models"));
            var diagnosticsTexts = SettingsFormTestSupport.TextsIn(SettingsFormTestSupport.Tab(form, "Diagnostics"));

            Assert.Contains("Restart Murmur to use the new Transcription Model.", modelsTexts);
            Assert.Contains("test-q8 is now the active Transcription Model. Restart Murmur to use it.", modelsTexts);
            Assert.Contains("Unknown Transcription Model.", modelsTexts);
            Assert.Contains(
                modelsTexts,
                text => text.StartsWith("The active or loaded Transcription Model cannot be deleted.", StringComparison.Ordinal));

            var restartButton = SettingsFormTestSupport.Descendants(SettingsFormTestSupport.Tab(form, "Models"))
                .OfType<Button>()
                .Single(button => button.Text == "Restart Murmur");
            Assert.True(restartButton.Enabled);

            var restartIndex = Array.IndexOf(modelsTexts, "Restart Murmur");
            var restartNoticeIndex = Array.IndexOf(modelsTexts, "Restart Murmur to use the new Transcription Model.");
            var firstCardIndex = Array.IndexOf(modelsTexts, modelsTexts.First(text => text.StartsWith("test-fp16", StringComparison.Ordinal)));
            var statusIndex = Array.IndexOf(modelsTexts, "test-q8 is now the active Transcription Model. Restart Murmur to use it.");
            var vadIndex = Array.IndexOf(modelsTexts, modelsTexts.First(text => text.StartsWith("Silero VAD:", StringComparison.Ordinal)));
            Assert.True(Array.IndexOf(modelsTexts, "Transcription Models") < restartNoticeIndex);
            Assert.True(restartNoticeIndex < restartIndex);
            Assert.True(restartIndex < firstCardIndex);
            Assert.True(firstCardIndex < vadIndex);
            Assert.True(vadIndex < statusIndex);
            Assert.True(statusIndex < Array.IndexOf(modelsTexts, "Unknown Transcription Model."));
            Assert.True(Array.IndexOf(
                modelsTexts,
                modelsTexts.Single(text => text.StartsWith("The active or loaded Transcription Model cannot be deleted.", StringComparison.Ordinal))) > statusIndex);

            Assert.DoesNotContain("Restart Murmur to use the new Transcription Model.", diagnosticsTexts);
            Assert.DoesNotContain("Unknown Transcription Model.", diagnosticsTexts);
        });
    }

    [Fact]
    public void Hardware_report_values_render_exactly_once_across_settings_window_and_not_in_disabled_reasons()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(
            catalog: ModelCatalog.Default,
            hardware: ModelsDiagnosticsTestHarness.SupportedHardware(
                gpuName: "NVIDIA GeForce RTX 4070 Laptop GPU",
                vramMb: 2777,
                freeDiskBytes: 123_000_000L));
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var formTexts = SettingsFormTestSupport.TextsIn(form);
            var modelsTexts = SettingsFormTestSupport.TextsIn(SettingsFormTestSupport.Tab(form, "Models"));
            var diagnosticsTexts = SettingsFormTestSupport.TextsIn(SettingsFormTestSupport.Tab(form, "Diagnostics"));
            var hardwareValues = new[]
            {
                "NVIDIA GeForce RTX 4070 Laptop GPU",
                "2,777 MB total VRAM",
                "2,777",
                "123 MB free disk",
                "123 MB",
                "CUDA 12 runtime available",
            };

            foreach (var value in hardwareValues)
            {
                Assert.Equal(1, formTexts.Count(text => text.Contains(value, StringComparison.Ordinal)));
                Assert.Equal(1, modelsTexts.Count(text => text.Contains(value, StringComparison.Ordinal)));
                Assert.DoesNotContain(diagnosticsTexts, text => text.Contains(value, StringComparison.Ordinal));
            }

            Assert.Contains(modelsTexts, text =>
                text.StartsWith("Status: ", StringComparison.Ordinal) &&
                text.Contains("Needs 2,994 MB VRAM and", StringComparison.Ordinal) &&
                text.Contains("free disk", StringComparison.OrdinalIgnoreCase) &&
                text.Contains("Silero VAD", StringComparison.Ordinal));
            Assert.DoesNotContain(modelsTexts, text =>
                text.StartsWith("Status: ", StringComparison.Ordinal) &&
                (text.Contains("2,777", StringComparison.Ordinal) || text.Contains("123 MB", StringComparison.Ordinal)));
        });
    }

    [Fact]
    public void Setup_banner_stays_above_tabs_with_unchanged_styling_and_blocking()
    {
        var setupState = new SetupState(ModelMissing: true, VadMissing: false, HardwareUnsupported: false);
        using var settings = new SettingsTestHarness(setupState: setupState);
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            form.Show();
            var tabs = SettingsFormTestSupport.Tabs(form);
            var banner = SettingsFormTestSupport.Descendants(form)
                .OfType<Label>()
                .Single(label => label.BackColor == Color.LightGoldenrodYellow);

            Assert.True(banner.Visible);
            Assert.Equal(setupState.Message, banner.Text);
            Assert.Contains("Open Models", banner.Text);
            Assert.Equal(new Padding(8), banner.Padding);
            Assert.True(banner.AutoSize);
            Assert.Same(banner.Parent, tabs.Parent);
            Assert.True(
                banner.Bounds.Bottom <= tabs.Bounds.Top,
                $"banner={banner.Bounds}, tabs={tabs.Bounds}, parent={banner.Parent!.Bounds}");
        });

        using var readySettings = new SettingsTestHarness();
        using var readyModels = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(readySettings, readyModels, form =>
        {
            form.Show();
            var banner = SettingsFormTestSupport.Descendants(form)
                .OfType<Label>()
                .Single(label => label.BackColor == Color.LightGoldenrodYellow);
            Assert.False(banner.Visible);
            Assert.Equal(string.Empty, banner.Text);
        });
    }

    [Fact]
    public void Settings_window_shows_the_app_icon_not_the_framework_default()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            Assert.True(form.ShowIcon);
            Assert.NotNull(form.Icon);

            using var actualBitmap = form.Icon!.ToBitmap();
            var actualPixels = IconTestSupport.ArgbPixels(actualBitmap);
            Assert.Equal(IconTestSupport.ExpectedAppIconPixels(form.Icon.Width, form.Icon.Height), actualPixels);
            Assert.Contains(Color.FromArgb(0x4C, 0x56, 0x6A).ToArgb(), actualPixels);
            Assert.Contains(Color.White.ToArgb(), actualPixels);

            using var defaultForm = new Form();
            if (defaultForm.Icon is { } defaultIcon)
            {
                using var defaultBitmap = defaultIcon.ToBitmap();
                Assert.NotEqual(IconTestSupport.ArgbPixels(defaultBitmap), actualPixels);
            }
        });
    }

    [Fact]
    public void Config_conflict_dialog_shows_the_app_icon()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            form.Show();
            File.WriteAllText(
                settings.ConfigPath,
                settings.ReadConfigText().Replace("\"Ctrl+Alt+D\"", "\"Ctrl+Alt+E\"", StringComparison.Ordinal));

            string? dialogTitle = null;
            var dialogShowsIcon = false;
            int[]? dialogPixels = null;
            Size? dialogIconSize = null;
            using var timer = new System.Windows.Forms.Timer { Interval = 25 };
            timer.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms
                    .Cast<Form>()
                    .FirstOrDefault(open => open.Text == "config.json changed");
                if (dialog is null)
                    return;

                timer.Stop();
                dialogTitle = dialog.Text;
                dialogShowsIcon = dialog.ShowIcon;
                if (dialog.Icon is { } icon)
                {
                    dialogIconSize = icon.Size;
                    using var bitmap = icon.ToBitmap();
                    dialogPixels = IconTestSupport.ArgbPixels(bitmap);
                }

                dialog.DialogResult = DialogResult.Cancel;
            };

            timer.Start();
            var result = settings.Presenter.SetHotkey("Ctrl+Shift+K");
            timer.Stop();

            Assert.Equal(SettingsApplyStatus.ConfigCancelled, result.Status);
            Assert.Equal("config.json changed", dialogTitle);
            Assert.True(dialogShowsIcon);
            Assert.NotNull(dialogIconSize);
            Assert.NotNull(dialogPixels);
            Assert.Equal(
                IconTestSupport.ExpectedAppIconPixels(dialogIconSize!.Value.Width, dialogIconSize.Value.Height),
                dialogPixels);
        });
    }

    [Fact]
    public void Models_tab_downloading_card_shows_progress_stage_and_cancel_and_updates_in_place()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        var gate = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        models.Source.Serve(models.Fp16.DownloadUrl, ct => gate.Task.WaitAsync(ct));
        models.Source.ServeText(models.VadArtifact.DownloadUrl, models.ContentForVad());

        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            SettingsFormTestSupport.Tabs(form).SelectedTab = modelsTab;
            form.Show();

            var download = models.Models.DownloadAsync(models.Fp16.Id);
            SettingsFormTestSupport.PumpUntil(() => models.Models.IsDownloadActive);
            SettingsFormTestSupport.PumpEvents();

            var card = TranscriptionModelCard(form, models.Fp16.Id);
            var cardTexts = SettingsFormTestSupport.TextsIn(card);
            Assert.Contains("Status: Downloading", cardTexts);
            var progressBar = Assert.Single(SettingsFormTestSupport.Descendants(card).OfType<ProgressBar>());
            var stageLabel = SettingsFormTestSupport.Descendants(card).OfType<Label>()
                .Single(label => label.Name == "ModelsCardProgressLabel_" + models.Fp16.Id);
            var cancelButton = SettingsFormTestSupport.Descendants(card).OfType<Button>()
                .Single(button => button.Text == "Cancel");
            Assert.Equal("Cancel", cancelButton.Text);
            Assert.Equal(new[] { "Cancel" }, TranscriptionModelCardButtons(card));
            Assert.True(progressBar.Visible);
            Assert.True(stageLabel.Visible);
            Assert.Equal(0, progressBar.Value);
            Assert.DoesNotContain(TranscriptionModelCardButtons(card), text => text is "Download" or "Use" or "Delete");
            Assert.Empty(TranscriptionModelCardButtons(TranscriptionModelCard(form, models.Q8.Id)));

            gate.SetResult(new BlockingDownloadStream(models.ContentFor(models.Fp16)[..1]));
            SettingsFormTestSupport.PumpUntil(() => progressBar.Value > 0);
            SettingsFormTestSupport.PumpEvents();

            Assert.Same(card, TranscriptionModelCard(form, models.Fp16.Id));
            Assert.Same(progressBar, SettingsFormTestSupport.Descendants(card).OfType<ProgressBar>().Single());
            Assert.Same(
                stageLabel,
                SettingsFormTestSupport.Descendants(card).OfType<Label>()
                    .Single(label => label.Name == "ModelsCardProgressLabel_" + models.Fp16.Id));
            Assert.Contains("ggml-test-fp16.bin", stageLabel.Text);
            Assert.Contains("%", stageLabel.Text);

            cancelButton.PerformClick();
            SettingsFormTestSupport.PumpUntil(() => download.IsCompleted && !models.Models.IsDownloadActive);
            SettingsFormTestSupport.PumpEvents();

            var failedCard = TranscriptionModelCard(form, models.Fp16.Id);
            Assert.Contains(
                SettingsFormTestSupport.TextsIn(failedCard),
                text => text.Contains("Download cancelled.", StringComparison.Ordinal));
            Assert.Equal(new[] { "Retry" }, TranscriptionModelCardButtons(failedCard));
            Assert.Empty(SettingsFormTestSupport.Descendants(failedCard).OfType<ProgressBar>());
        });
    }

    [Fact]
    public void Models_tab_restart_notice_and_button_sit_directly_above_list_only_when_required_and_follow_can_restart()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        models.InstallModel(models.Q8);
        models.InstallVad();
        models.Models.Refresh();

        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            SettingsFormTestSupport.Tabs(form).SelectedTab = modelsTab;
            form.Show();
            var restartLabel = SettingsFormTestSupport.Descendants(modelsTab).OfType<Label>()
                .Single(label => label.Name == "ModelsRestartRequiredLabel");
            var restartButton = SettingsFormTestSupport.Descendants(modelsTab).OfType<Button>()
                .Single(button => button.Text == "Restart Murmur");
            var listFlow = SettingsFormTestSupport.Descendants(modelsTab).OfType<FlowLayoutPanel>()
                .Single(panel => panel.Name == "ModelsListFlow");

            Assert.False(restartLabel.Visible);
            Assert.False(restartButton.Visible);

            var activated = models.Models.ActivateModel(models.Q8.Id);
            Assert.True(activated.RestartRequired);
            SettingsFormTestSupport.PumpEvents();

            Assert.True(restartLabel.Visible);
            Assert.True(restartButton.Visible);
            Assert.True(restartButton.Enabled);
            Assert.Equal("Restart Murmur to use the new Transcription Model.", restartLabel.Text);
            var controls = listFlow.Parent!.Controls.Cast<Control>().ToList();
            var labelIndex = controls.IndexOf(restartLabel);
            var buttonIndex = controls.IndexOf(restartButton);
            var listIndex = controls.IndexOf(listFlow);
            Assert.True(labelIndex >= 0);
            Assert.Equal(labelIndex + 1, buttonIndex);
            Assert.Equal(buttonIndex + 1, listIndex);

            models.Session.State = DictationSessionState.Listening;
            models.Models.Refresh();
            SettingsFormTestSupport.PumpEvents();
            Assert.True(restartButton.Visible);
            Assert.False(restartButton.Enabled);

            models.Session.State = DictationSessionState.Idle;
            models.Models.Refresh();
            SettingsFormTestSupport.PumpEvents();
            Assert.True(restartButton.Enabled);

            models.Source.Serve(
                models.Fp16.DownloadUrl,
                _ => Task.FromResult<Stream>(new BlockingDownloadStream(models.ContentFor(models.Fp16)[..1])));
            var download = models.Models.DownloadAsync(models.Fp16.Id);
            SettingsFormTestSupport.PumpUntil(() => models.Models.IsDownloadActive && models.Models.DownloadProgress > 0);
            SettingsFormTestSupport.PumpEvents();
            Assert.True(restartButton.Visible);
            Assert.False(restartButton.Enabled);

            models.Models.CancelDownload();
            SettingsFormTestSupport.PumpUntil(() => download.IsCompleted && !models.Models.IsDownloadActive);
            SettingsFormTestSupport.PumpEvents();
            Assert.True(restartButton.Visible);
            Assert.True(restartButton.Enabled);
        });
    }

    [Fact]
    public void Models_tab_failed_download_shows_inline_error_and_retry_and_shared_feedback_stays_below_list()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        models.Source.Serve(models.Fp16.DownloadUrl, _ => throw new HttpRequestException("offline"));
        models.Source.ServeText(models.VadArtifact.DownloadUrl, models.ContentForVad());

        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            var modelsTab = SettingsFormTestSupport.Tab(form, "Models");
            SettingsFormTestSupport.Tabs(form).SelectedTab = modelsTab;
            form.Show();

            var download = models.Models.DownloadAsync(models.Fp16.Id);
            SettingsFormTestSupport.PumpUntil(() => download.IsCompleted);
            SettingsFormTestSupport.PumpEvents();

            var failedCard = TranscriptionModelCard(form, models.Fp16.Id);
            var failedTexts = SettingsFormTestSupport.TextsIn(failedCard);
            Assert.Contains(failedTexts, text => text.Contains("offline", StringComparison.Ordinal));
            Assert.Equal(new[] { "Retry" }, TranscriptionModelCardButtons(failedCard));
            var otherCard = TranscriptionModelCard(form, models.Q8.Id);
            Assert.Equal(new[] { "Download" }, TranscriptionModelCardButtons(otherCard));
            Assert.DoesNotContain(
                SettingsFormTestSupport.TextsIn(otherCard),
                text => text.Contains("offline", StringComparison.Ordinal));

            var allModelsControls = new[] { modelsTab }
                .Concat(SettingsFormTestSupport.Descendants(modelsTab))
                .ToArray();
            Assert.DoesNotContain(allModelsControls, control => control.Name == "ModelsDownloadErrorLabel");
            Assert.DoesNotContain(allModelsControls.OfType<Button>(), button => button.Text is "Cancel download" or "Retry download");

            var listFlow = allModelsControls.OfType<FlowLayoutPanel>()
                .Single(panel => panel.Name == "ModelsListFlow");
            var controls = listFlow.Parent!.Controls.Cast<Control>().ToList();
            var listIndex = controls.IndexOf(listFlow);
            var statusLabel = allModelsControls.OfType<Label>()
                .Single(label => label.Name == "ModelsStatusLabel");
            var restartErrorLabel = allModelsControls.OfType<Label>()
                .Single(label => label.Name == "ModelsRestartErrorLabel");
            var activationPanel = allModelsControls.OfType<FlowLayoutPanel>()
                .Single(panel => panel.Name == "ModelsActivationErrorPanel");
            var deletePanel = allModelsControls.OfType<FlowLayoutPanel>()
                .Single(panel => panel.Name == "ModelsDeleteErrorPanel");
            Assert.True(controls.IndexOf(statusLabel.Parent!) > listIndex);
            Assert.True(controls.IndexOf(restartErrorLabel) > listIndex);
            Assert.True(controls.IndexOf(activationPanel) > listIndex);
            Assert.True(controls.IndexOf(deletePanel) > listIndex);

            models.Source.ServeText(models.Fp16.DownloadUrl, models.ContentFor(models.Fp16));
            var retryButton = SettingsFormTestSupport.Descendants(failedCard).OfType<Button>()
                .Single(button => button.Text == "Retry");
            retryButton.PerformClick();
            SettingsFormTestSupport.PumpUntil(() =>
                !models.Models.IsDownloadActive &&
                models.Models.TranscriptionModels.Single(i => i.Id == models.Fp16.Id).IsInstalled);
            SettingsFormTestSupport.PumpEvents();

            var installedCard = TranscriptionModelCard(form, models.Fp16.Id);
            Assert.Contains("Status: Active", SettingsFormTestSupport.TextsIn(installedCard));
            Assert.Empty(TranscriptionModelCardButtons(installedCard));
            Assert.DoesNotContain(
                SettingsFormTestSupport.TextsIn(installedCard),
                text => text.Contains("offline", StringComparison.Ordinal));
        });
    }

    private static TableLayoutPanel TranscriptionModelCard(SettingsForm form, string transcriptionModelId) =>
        SettingsFormTestSupport.Descendants(SettingsFormTestSupport.Tab(form, "Models"))
            .OfType<TableLayoutPanel>()
            .Single(card => card.Name == "ModelsCard_" + transcriptionModelId);

    private static string[] TranscriptionModelCardButtons(Control card) =>
        SettingsFormTestSupport.Descendants(card)
            .OfType<Button>()
            .Where(button => !button.Name.StartsWith("ModelsDetailsButton_", StringComparison.Ordinal))
            .Select(button => button.Text)
            .ToArray();

    private static Button TranscriptionModelDetailsButton(Control card) =>
        SettingsFormTestSupport.Descendants(card)
            .OfType<Button>()
            .Single(button => button.Name.StartsWith("ModelsDetailsButton_", StringComparison.Ordinal));

    private static Control TranscriptionModelDetailsPanel(Control card) =>
        SettingsFormTestSupport.Descendants(card)
            .Single(control => control.Name.StartsWith("ModelsDetailsPanel_", StringComparison.Ordinal));
}
