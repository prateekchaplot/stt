using System.Drawing;
using Stt.Models;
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
    public void Models_tab_holds_transcription_model_management_sections_in_order_and_not_diagnostics()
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

            Assert.Contains("Hardware Report", modelsTexts);
            Assert.Contains("NVIDIA GPU: NVIDIA GeForce RTX 4060 Laptop GPU", modelsTexts);
            Assert.Contains("Total VRAM: 8,188 MB total VRAM", modelsTexts);
            Assert.Contains("Disk: 200 GB free disk", modelsTexts);
            Assert.Contains("Runtime: CUDA 12 runtime available", modelsTexts);
            Assert.Contains(modelsTexts, text => text.StartsWith("Active Transcription Model: ", StringComparison.Ordinal));

            Assert.Contains("Transcription Model catalog", modelsTexts);
            Assert.Contains(modelsTexts, text => text.StartsWith("test-fp16", StringComparison.Ordinal));
            Assert.Contains(modelsTexts, text => text.StartsWith("test-q8", StringComparison.Ordinal));
            var progressBar = Assert.Single(allModelsControls.OfType<ProgressBar>());
            Assert.False(progressBar.Visible);
            Assert.Contains(allModelsControls.OfType<Button>(), button => button.Text == "Cancel download");
            Assert.Contains(allModelsControls.OfType<Button>(), button => button.Text == "Retry");

            Assert.Contains("Installed Transcription Models", modelsTexts);
            Assert.Contains("Silero VAD: missing", modelsTexts);
            Assert.Contains(allModelsControls.OfType<Button>(), button => button.Text == "Repair Silero VAD");
            Assert.Contains(allModelsControls.OfType<Button>(), button => button.Text == "Restart stt");

            Assert.True(
                Array.IndexOf(modelsTexts, "Hardware Report") <
                Array.IndexOf(modelsTexts, "Transcription Model catalog"));
            Assert.True(
                Array.IndexOf(modelsTexts, "Transcription Model catalog") <
                Array.IndexOf(modelsTexts, "Installed Transcription Models"));
            Assert.True(
                Array.IndexOf(modelsTexts, "Installed Transcription Models") <
                Array.IndexOf(modelsTexts, "Restart stt"));

            Assert.DoesNotContain(modelsTexts, text => text.StartsWith("stt version:", StringComparison.Ordinal));
            Assert.DoesNotContain("Open data folder", modelsTexts);
            Assert.DoesNotContain("Open logs folder", modelsTexts);
            Assert.DoesNotContain("THIRD-PARTY-NOTICES", modelsTexts);

            Assert.DoesNotContain("Hardware Report", diagnosticsTexts);
            Assert.DoesNotContain("Transcription Model catalog", diagnosticsTexts);
            Assert.DoesNotContain("Installed Transcription Models", diagnosticsTexts);
            Assert.DoesNotContain("Silero VAD: missing", diagnosticsTexts);
            Assert.DoesNotContain("Restart stt", diagnosticsTexts);
            Assert.Empty(SettingsFormTestSupport.Descendants(diagnosticsTab).OfType<ProgressBar>());
        });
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

            Assert.Contains("stt version: 1.1", diagnosticsTexts);
            Assert.DoesNotContain(diagnosticsTexts, text => text.Contains("1.1.0", StringComparison.Ordinal));
            var dataButton = diagnosticsControls.OfType<Button>().Single(button => button.Text == "Open data folder");
            var logsButton = diagnosticsControls.OfType<Button>().Single(button => button.Text == "Open logs folder");
            Assert.Contains("THIRD-PARTY-NOTICES", diagnosticsTexts);

            var notices = diagnosticsControls.OfType<TextBox>().Single(textBox => textBox.ReadOnly && textBox.Multiline);
            Assert.Contains("stt - THIRD-PARTY NOTICES", notices.Text);
            Assert.Contains("Silero VAD", notices.Text);

            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("NVIDIA GPU:", StringComparison.Ordinal));
            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("Total VRAM:", StringComparison.Ordinal));
            Assert.DoesNotContain(diagnosticsTexts, text => text.StartsWith("Active Transcription Model:", StringComparison.Ordinal));

            Assert.DoesNotContain(modelsTexts, text => text.StartsWith("stt version:", StringComparison.Ordinal));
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

            Assert.Contains("Restart stt to use the new Transcription Model.", modelsTexts);
            Assert.Contains("test-q8 is now the active Transcription Model. Restart stt to use it.", modelsTexts);
            Assert.Contains("Unknown Transcription Model.", modelsTexts);
            Assert.Contains(
                modelsTexts,
                text => text.StartsWith("The active or loaded Transcription Model cannot be deleted.", StringComparison.Ordinal));

            Assert.Contains(
                SettingsFormTestSupport.Descendants(SettingsFormTestSupport.Tab(form, "Models")).OfType<Button>(),
                button => button.Text == "Restart stt");

            var restartIndex = Array.IndexOf(modelsTexts, "Restart stt");
            var statusIndex = Array.IndexOf(modelsTexts, "test-q8 is now the active Transcription Model. Restart stt to use it.");
            Assert.True(statusIndex > Array.IndexOf(modelsTexts, "Silero VAD: missing"));
            Assert.True(statusIndex < restartIndex);
            Assert.True(restartIndex > Array.IndexOf(modelsTexts, "Installed Transcription Models"));
            Assert.True(Array.IndexOf(modelsTexts, "Unknown Transcription Model.") > restartIndex);
            Assert.True(Array.IndexOf(
                modelsTexts,
                modelsTexts.Single(text => text.StartsWith("The active or loaded Transcription Model cannot be deleted.", StringComparison.Ordinal))) > restartIndex);

            Assert.DoesNotContain("Restart stt to use the new Transcription Model.", diagnosticsTexts);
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
            var actualPixels = ArgbPixels(actualBitmap);
            Assert.Equal(ExpectedAppIconPixels(form.Icon.Width, form.Icon.Height), actualPixels);
            Assert.Contains(Color.FromArgb(0x1A, 0x73, 0xE8).ToArgb(), actualPixels);
            Assert.Contains(Color.White.ToArgb(), actualPixels);

            using var defaultForm = new Form();
            if (defaultForm.Icon is { } defaultIcon)
            {
                using var defaultBitmap = defaultIcon.ToBitmap();
                Assert.NotEqual(ArgbPixels(defaultBitmap), actualPixels);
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
                    dialogPixels = ArgbPixels(bitmap);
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
                ExpectedAppIconPixels(dialogIconSize!.Value.Width, dialogIconSize.Value.Height),
                dialogPixels);
        });
    }

    private static int[] ExpectedAppIconPixels(int width, int height)
    {
        using var expectedIcon = new Icon(
            RepoPaths.FilePath("src", "Stt", "app.ico"),
            new Size(width, height));
        using var expectedBitmap = expectedIcon.ToBitmap();
        return ArgbPixels(expectedBitmap);
    }

    private static int[] ArgbPixels(Bitmap bitmap)
    {
        var pixels = new int[bitmap.Width * bitmap.Height];
        var index = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
                pixels[index++] = bitmap.GetPixel(x, y).ToArgb();
        }

        return pixels;
    }
}
