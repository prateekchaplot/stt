using Stt.Config;
using Stt.Hardware;
using Stt.Models;
using Stt.Notices;
using Stt.Sessions;
using Stt.Settings;

namespace Stt.Tests;

public sealed class ModelsDiagnosticsPresenterTests
{
    [Fact]
    public void Diagnostics_show_gpu_vram_free_disk_runtime_version_and_active_model()
    {
        using var h = new ModelsDiagnosticsTestHarness();

        var m = h.Models;

        Assert.True(m.IsHardwareSupported);
        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", m.GpuNameText);
        Assert.Contains("8,188", m.VramText);
        Assert.Contains("MB", m.VramText);
        Assert.Contains("200", m.FreeDiskText);
        Assert.Contains("GB", m.FreeDiskText);
        Assert.Contains("CUDA", m.RuntimeStatusText);
        Assert.Contains("available", m.RuntimeStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("1.0.0-test", m.AppVersionText);
        Assert.Contains("test-fp16", m.ActiveModelText);
        Assert.Null(m.GuidanceText);
        Assert.False(m.HasGuidance);
    }

    [Fact]
    public void Unsupported_hardware_shows_copyable_guidance_without_auto_install()
    {
        var hardware = ModelsDiagnosticsTestHarness.UnsupportedNoGpuHardware();
        using var h = new ModelsDiagnosticsTestHarness(hardware: hardware);
        h.InstallVad();

        var m = h.Models;

        Assert.False(m.IsHardwareSupported);
        Assert.Equal("No NVIDIA GPU detected", m.GpuNameText);
        Assert.Contains("No NVIDIA GPU", m.GuidanceText);
        Assert.Contains("driver", m.GuidanceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("does not install", m.GuidanceText, StringComparison.OrdinalIgnoreCase);
        Assert.True(m.HasGuidance);
        Assert.True(m.CopyGuidance());
        Assert.Equal(hardware.Guidance, Assert.Single(h.Shell.ClipboardTexts));
        Assert.All(m.TranscriptionModels, item =>
        {
            Assert.False(item.IsEnabled);
            Assert.False(item.CanDownload);
            Assert.Contains("Unsupported hardware", item.DisabledReason);
        });
        Assert.Empty(h.Source.RequestedUrls);
    }

    [Fact]
    public void Missing_runtime_guidance_is_shown_for_bundled_runtime_problem()
    {
        var hardware = ModelsDiagnosticsTestHarness.UnsupportedRuntimeHardware();
        using var h = new ModelsDiagnosticsTestHarness(hardware: hardware);

        var m = h.Models;

        Assert.False(m.IsHardwareSupported);
        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", m.GpuNameText);
        Assert.Contains("cudart64_12.dll", m.RuntimeStatusText);
        Assert.Contains("cudart64_12.dll", m.GuidanceText);
        Assert.Contains("do not install a system-wide CUDA runtime", m.GuidanceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("incomplete", m.GuidanceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("missing", m.RuntimeStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.True(m.CopyGuidance());
        Assert.Equal(hardware.Guidance, Assert.Single(h.Shell.ClipboardTexts));
    }

    [Fact]
    public void Catalog_shows_exact_sizes_reference_measurements_accuracy_and_recommendation()
    {
        using var h = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default);

        var items = h.Models.TranscriptionModels;

        Assert.Equal(2, items.Count);
        var fp16 = items.Single(i => i.Model.Id == ModelCatalog.Fp16Entry.Id);
        var q8 = items.Single(i => i.Model.Id == ModelCatalog.Q8Entry.Id);

        Assert.Equal("large-v3-turbo fp16", fp16.DisplayName);
        Assert.Contains("1,624,555,275", fp16.ExactBytesText);
        Assert.Equal(1_624_555_275L, fp16.ExactBytes);
        Assert.StartsWith("SHA-256: ", fp16.Sha256Text);
        Assert.Contains(fp16.Model.Sha256, fp16.Sha256Text);
        Assert.Equal("Recommended", fp16.RecommendedLabel);
        Assert.Contains("corpus", fp16.ReferenceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RTF", fp16.ReferenceText);
        Assert.Contains("0.032", fp16.ReferenceText);
        Assert.Contains("0.034", fp16.ReferenceText);
        Assert.Contains("load", fp16.ReferenceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("120 s clip", fp16.ReferenceText);
        Assert.Contains("5 s clip", fp16.ReferenceText);
        Assert.Contains("2,994", fp16.VramText);
        Assert.Contains("peak VRAM", fp16.VramText);
        Assert.DoesNotContain("RTX 4060 Laptop", fp16.VramText);
        Assert.DoesNotContain("reference", fp16.VramText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("RTX 4060 Laptop", fp16.ReferenceText);
        Assert.DoesNotContain("Reference Machine", fp16.ReferenceText);
        Assert.Contains("0.0412", fp16.AccuracyText);
        Assert.Contains("validation", fp16.AccuracyText, StringComparison.OrdinalIgnoreCase);
        Assert.True(fp16.IsEnabled);
        Assert.True(fp16.CanDownload);
        Assert.True(fp16.IsRecommended);
        Assert.False(q8.IsRecommended);

        Assert.Equal("large-v3-turbo q8_0", q8.DisplayName);
        Assert.Contains("874,188,075", q8.ExactBytesText);
        Assert.DoesNotContain("RTX 4060 Laptop", q8.ReferenceText);
        Assert.DoesNotContain("Reference Machine", q8.ReferenceText);
        Assert.Contains("2,312", q8.VramText);
        Assert.DoesNotContain("RTX 4060 Laptop", q8.VramText);
        Assert.Equal("not measured", q8.AccuracyText);
        Assert.True(q8.IsEnabled);
        Assert.True(q8.CanDownload);
    }

    [Fact]
    public void Cards_expose_at_a_glance_summaries_with_full_accuracy_retained_for_details()
    {
        using var h = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default);

        var items = h.Models.TranscriptionModels;
        var fp16 = items.Single(i => i.Model.Id == ModelCatalog.Fp16Entry.Id);
        var q8 = items.Single(i => i.Model.Id == ModelCatalog.Q8Entry.Id);

        Assert.Contains("1.62 GB", fp16.SummaryText);
        Assert.Contains("2,994 MB peak VRAM", fp16.SummaryText);
        Assert.Contains("RTF 0.032–0.034", fp16.SummaryText);
        Assert.Contains("0.0412 content WER", fp16.SummaryText);
        Assert.DoesNotContain("validation", fp16.SummaryText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1,624,555,275", fp16.SummaryText);
        Assert.DoesNotContain(fp16.Model.Sha256, fp16.SummaryText);
        Assert.DoesNotContain("corpus", fp16.SummaryText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("RTF 0.032–0.034", fp16.SpeedSummaryText);
        Assert.Equal("0.0412 content WER", fp16.AccuracySummaryText);
        Assert.Contains("0.0412", fp16.AccuracyText);
        Assert.Contains("validation", fp16.AccuracyText, StringComparison.OrdinalIgnoreCase);

        Assert.Equal("RTF 0.032", q8.SpeedSummaryText);
        Assert.Equal("not measured", q8.AccuracySummaryText);
        Assert.Equal("not measured", q8.AccuracyText);
        Assert.Contains("not measured", q8.SummaryText);
    }

    [Fact]
    public void Shared_reference_machine_note_is_emitted_once_when_all_entries_share_the_machine()
    {
        using var h = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default);

        Assert.Equal(
            "Reference Machine: " + ModelCatalog.Fp16Entry.Reference.Machine,
            h.Models.ReferenceMachineText);
        Assert.All(h.Models.TranscriptionModels, item =>
        {
            Assert.DoesNotContain("Reference Machine", item.ReferenceText);
            Assert.Contains("corpus:", item.ReferenceText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("120 s clip", item.ReferenceText);
            Assert.Contains("5 s clip", item.ReferenceText);
        });
    }

    [Fact]
    public void Mixed_reference_machine_catalog_omits_shared_note_and_labels_each_card()
    {
        var fp16 = ModelCatalog.Fp16Entry with
        {
            Reference = ModelCatalog.Fp16Entry.Reference with { Machine = "Machine Alpha" },
        };
        var q8 = ModelCatalog.Q8Entry with
        {
            Reference = ModelCatalog.Q8Entry.Reference with { Machine = "Machine Beta" },
        };
        using var h = new ModelsDiagnosticsTestHarness(
            catalog: ModelCatalog.FromEntries(new[] { fp16, q8 }));

        Assert.Null(h.Models.ReferenceMachineText);
        var items = h.Models.TranscriptionModels;
        var fp16Item = items.Single(i => i.Id == fp16.Id);
        var q8Item = items.Single(i => i.Id == q8.Id);

        Assert.StartsWith("Reference Machine: Machine Alpha;", fp16Item.ReferenceText);
        Assert.DoesNotContain("Machine Beta", fp16Item.ReferenceText);
        Assert.StartsWith("Reference Machine: Machine Beta;", q8Item.ReferenceText);
        Assert.DoesNotContain("Machine Alpha", q8Item.ReferenceText);
        Assert.Contains("corpus:", fp16Item.ReferenceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("120 s clip", fp16Item.ReferenceText);
        Assert.Contains("5 s clip", fp16Item.ReferenceText);
    }

    [Fact]
    public void Fitting_not_installed_transcription_model_offers_download_only_and_ignores_other_actions()
    {
        using var h = new ModelsDiagnosticsTestHarness();

        var items = h.Models.TranscriptionModels;

        Assert.Equal(new[] { h.Fp16.Id, h.Q8.Id }, items.Select(i => i.Id));
        Assert.All(items, item =>
        {
            Assert.False(item.IsInstalled);
            Assert.False(item.IsPartial);
            Assert.Equal("Not installed", item.StatusText);
            Assert.True(item.CanDownload);
            Assert.Equal("Download", item.DownloadButtonText);
            Assert.False(item.CanActivate);
            Assert.False(item.CanDelete);
        });
        Assert.False(items.Single(i => i.Id == h.Q8.Id).IsActive);
    }

    [Fact]
    public void Catalog_disables_non_fitting_models_with_reason_and_keeps_highest_measured_fitting_recommended()
    {
        // 2,500 MB fits q8_0 (2,312 MB) but not fp16 (2,994 MB).
        var hardware = ModelsDiagnosticsTestHarness.SupportedHardware(vramMb: 2500);
        using var h = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default, hardware: hardware);

        var items = h.Models.TranscriptionModels;
        var fp16 = items.Single(i => i.Model.Id == ModelCatalog.Fp16Entry.Id);
        var q8 = items.Single(i => i.Model.Id == ModelCatalog.Q8Entry.Id);

        Assert.False(fp16.IsEnabled);
        Assert.False(fp16.CanDownload);
        Assert.False(fp16.IsRecommended);
        Assert.NotNull(fp16.DisabledReason);
        Assert.Contains("VRAM", fp16.DisabledReason);
        Assert.True(q8.IsEnabled);
        Assert.True(q8.IsRecommended);
        Assert.True(q8.CanDownload);
        Assert.Null(q8.DisabledReason);
    }

    [Fact]
    public void Catalog_disables_models_when_free_disk_insufficient()
    {
        var hardware = ModelsDiagnosticsTestHarness.SupportedHardware(freeDiskBytes: 100_000_000L);
        using var h = new ModelsDiagnosticsTestHarness(catalog: ModelCatalog.Default, hardware: hardware);

        var items = h.Models.TranscriptionModels;

        Assert.All(items, item =>
        {
            Assert.False(item.IsEnabled);
            Assert.False(item.CanDownload);
            Assert.False(item.IsRecommended);
            Assert.Contains("disk", item.DisabledReason, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Contains("No catalog Transcription Model fits", h.Models.GuidanceText);
    }

    [Fact]
    public void License_viewer_data_and_log_folder_actions_use_notices_and_shell_seam()
    {
        using var h = new ModelsDiagnosticsTestHarness();

        var m = h.Models;

        Assert.Equal(ThirdPartyNotices.RenderText(), m.NoticesText);
        Assert.Contains("Silero VAD", m.NoticesText);
        Assert.Contains("NVIDIA CUDA", m.NoticesText);
        Assert.Contains("Whisper.net", m.NoticesText);

        m.OpenDataFolder();
        m.OpenLogsFolder();

        Assert.Equal(new[] { h.Paths.DataDirectory, h.Paths.LogsDirectory }, h.Shell.OpenedFolders);
        Assert.Null(m.ShellError);
    }

    [Fact]
    public void Folder_or_clipboard_failure_is_reported_inline_without_throwing()
    {
        using var h = new ModelsDiagnosticsTestHarness(hardware: ModelsDiagnosticsTestHarness.UnsupportedNoGpuHardware());
        h.Shell.OnOpenFolder = _ => throw new IOException("explorer unavailable");
        h.Shell.OnSetClipboardText = _ => throw new InvalidOperationException("clipboard busy");

        h.Models.OpenDataFolder();
        Assert.Contains("explorer unavailable", h.Models.ShellError, StringComparison.OrdinalIgnoreCase);

        h.Models.OpenLogsFolder();
        Assert.NotNull(h.Models.ShellError);

        Assert.False(h.Models.CopyGuidance());
        Assert.Contains("clipboard busy", h.Models.ShellError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Download_starts_only_on_explicit_request_installs_model_and_vad_and_refreshes_setup()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        Assert.Empty(h.Source.RequestedUrls);
        Assert.False(h.Models.IsDownloadActive);
        h.Source.ServeText(h.Fp16.DownloadUrl, h.ContentFor(h.Fp16));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var result = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.False(h.Models.IsDownloadActive);
        Assert.Null(h.Models.DownloadError);
        Assert.Contains("installed", h.Models.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { h.Fp16.DownloadUrl, h.VadArtifact.DownloadUrl }, h.Source.RequestedUrls);
        Assert.True(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(File.Exists(h.VadArtifact.LocalPath(h.Paths.ModelsDirectory)));
        var catalog = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
        Assert.True(catalog.IsInstalled);
        Assert.True(catalog.IsActive);
        Assert.False(catalog.CanDownload);
        Assert.Equal("Active", catalog.StatusText);
        Assert.True(h.Models.IsSileroVadInstalled);
        Assert.Contains("installed", h.Models.SileroVadStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(h.SetupStates.LastOrDefault());
        Assert.True(h.SetupStates[^1].IsReady);
        Assert.False(h.Models.RestartRequired);
    }

    [Fact]
    public void Switching_back_to_loaded_model_clears_restart_required()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();

        var away = h.Models.ActivateModel(h.Q8.Id);
        Assert.True(away.RestartRequired);
        Assert.True(h.Models.RestartRequired);

        var back = h.Models.ActivateModel(h.Fp16.Id);

        Assert.Equal(ModelActivationStatus.Activated, back.Status);
        Assert.False(back.RestartRequired);
        Assert.False(h.Models.RestartRequired);
        Assert.Null(h.Models.RestartRequiredMessage);
    }

    [Fact]
    public async Task Pre_load_download_does_not_auto_activate_when_usable_active_model_exists()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: false);
        h.InstallModel(h.Fp16);
        h.InstallVad();
        h.Models.Refresh();
        h.Source.ServeText(h.Q8.DownloadUrl, h.ContentFor(h.Q8));

        var result = await h.Models.DownloadAsync(h.Q8.Id);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.Contains(h.Fp16.DisplayName, h.Models.ActiveModelText);
        Assert.Equal(Path.GetFullPath(h.Fp16.LocalPath(h.Paths.ModelsDirectory)), h.ReadConfigFile().Model.File);
        Assert.False(h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id).IsActive);
        Assert.True(h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id).CanActivate);
        Assert.False(h.Models.RestartRequired);
    }

    [Fact]
    public async Task Activation_is_denied_for_non_fitting_model_and_vad_repair_is_guarded()
    {
        var hardware = ModelsDiagnosticsTestHarness.SupportedHardware(vramMb: 2500);
        using (var h = new ModelsDiagnosticsTestHarness(hardware: hardware))
        {
            h.InstallModel(h.Fp16);
            h.InstallModel(h.Q8);
            h.InstallVad();
            h.Models.Refresh();
            var before = h.ReadConfigFile().Model.File;

            var denied = h.Models.ActivateModel(h.Fp16.Id);

            Assert.Equal(ModelActivationStatus.Disabled, denied.Status);
            Assert.Contains("VRAM", h.Models.ActivationError);
            Assert.Equal(before, h.ReadConfigFile().Model.File);
            var fp16Item = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
            Assert.False(fp16Item.CanActivate);
            Assert.Contains("VRAM", fp16Item.DisabledReason);
        }

        using (var unsupported = new ModelsDiagnosticsTestHarness(
                   hardware: ModelsDiagnosticsTestHarness.UnsupportedNoGpuHardware()))
        {
            unsupported.InstallModel(unsupported.Fp16);
            unsupported.Models.Refresh();

            Assert.False(unsupported.Models.CanRepairVad);
            var repair = await unsupported.Models.RepairVadAsync();

            Assert.Equal(ModelProvisioningStatus.Failed, repair.Status);
            Assert.Equal(ModelProvisioningErrorKind.Rejected, repair.Error!.Kind);
            Assert.Empty(unsupported.Source.RequestedUrls);
        }
    }

    [Fact]
    public async Task Download_completion_and_auto_activation_are_dispatched_to_ui_thread()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: false);
        var dispatched = 0;
        h.Models.UiThreadInvoke = action =>
        {
            dispatched++;
            return action();
        };
        h.Source.ServeText(h.Q8.DownloadUrl, h.ContentFor(h.Q8));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var result = await h.Models.DownloadAsync(h.Q8.Id);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.True(dispatched >= 1);
        Assert.Contains(h.Q8.DisplayName, h.Models.ActiveModelText);
        Assert.Equal(Path.GetFullPath(h.Q8.LocalPath(h.Paths.ModelsDirectory)), h.ReadConfigFile().Model.File);
    }

    [Fact]
    public async Task Busy_download_rejection_does_not_mutate_active_download_state()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);

        var busy = await h.Models.DownloadAsync(h.Q8.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, busy.Status);
        Assert.Equal(ModelProvisioningErrorKind.Busy, busy.Error!.Kind);
        Assert.True(h.Models.IsDownloadActive);
        Assert.Equal(h.Fp16.Id, h.Models.ActiveDownloadModelId);
        Assert.Null(h.Models.DownloadError);
        Assert.False(h.Models.CanRetryDownload);

        h.Models.CancelDownload();
        var result = await download;
        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
    }

    [Fact]
    public async Task Download_progress_raises_progress_event_without_full_state_events()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        var stateEvents = 0;
        var progressEvents = 0;
        h.Models.StateChanged += () => Interlocked.Increment(ref stateEvents);
        h.Models.DownloadProgressChanged += () => Interlocked.Increment(ref progressEvents);

        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);
        await WaitUntilAsync(() => Volatile.Read(ref progressEvents) > 0);

        Assert.Equal(1, Volatile.Read(ref stateEvents));
        Assert.True(Volatile.Read(ref progressEvents) >= 1);

        h.Models.CancelDownload();
        await download;
    }

    [Fact]
    public async Task Closing_during_download_confirms_cancels_waits_and_cleans_up_partial()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);
        using var presenter = new SettingsPresenter(h.Settings, SetupState.Ready, h.Log, h.Models);
        presenter.Confirm = _ => true;

        var closed = await presenter.TryCloseAsync();

        Assert.True(closed);
        Assert.False(h.Models.IsDownloadActive);
        var result = await download;
        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("cancel", h.Models.DownloadError, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.Exists(h.Paths.ModelsDirectory)
            ? Directory.GetFiles(h.Paths.ModelsDirectory, "*.part")
            : Array.Empty<string>());
    }

    [Fact]
    public void Failed_activation_write_offers_retry_and_retry_applies()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();
        ModelActivationResult failed;
        using (var lockStream = new FileStream(h.Paths.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = h.Models.ActivateModel(h.Q8.Id);
        }

        Assert.Equal(ModelActivationStatus.ConfigWriteFailed, failed.Status);
        Assert.True(h.Models.CanRetryActivation);
        Assert.NotNull(h.Models.ActivationError);

        var retried = h.Models.RetryActivation();

        Assert.NotNull(retried);
        Assert.Equal(ModelActivationStatus.Activated, retried!.Status);
        Assert.False(h.Models.CanRetryActivation);
        Assert.Null(h.Models.ActivationError);
        Assert.Equal(Path.GetFullPath(h.Q8.LocalPath(h.Paths.ModelsDirectory)), h.ReadConfigFile().Model.File);
        Assert.True(h.Models.RestartRequired);
    }

    [Fact]
    public void Failed_delete_offers_retry_and_retry_deletes()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();
        ModelDeleteResult failed;
        var q8Path = h.Q8.LocalPath(h.Paths.ModelsDirectory);
        using (var lockStream = new FileStream(q8Path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            failed = h.Models.DeleteModel(h.Q8.Id);
        }

        Assert.Equal(ModelDeleteStatus.FileError, failed.Status);
        Assert.True(h.Models.CanRetryDelete);
        Assert.NotNull(h.Models.DeleteError);

        var retried = h.Models.RetryDelete();

        Assert.NotNull(retried);
        Assert.True(retried!.IsDeleted);
        Assert.False(h.Models.CanRetryDelete);
        Assert.Null(h.Models.DeleteError);
        Assert.False(File.Exists(q8Path));
    }

    [Fact]
    public void Loaded_model_stays_protected_from_deletion_after_switch_until_restart()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();
        h.ConfirmResult = true;
        var switched = h.Models.ActivateModel(h.Q8.Id);
        Assert.True(switched.RestartRequired);

        var items = h.Models.TranscriptionModels;
        Assert.False(items.Single(i => i.Id == h.Fp16.Id).CanDelete);
        Assert.False(items.Single(i => i.Id == h.Q8.Id).CanDelete);
        var confirmCount = h.ConfirmMessages.Count;
        var deleteLoaded = h.Models.DeleteModel(h.Fp16.Id);

        Assert.Equal(ModelDeleteStatus.ActiveModelProtected, deleteLoaded.Status);
        Assert.Equal(confirmCount, h.ConfirmMessages.Count);
        Assert.True(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
    }

    [Fact]
    public async Task Download_shows_progress_and_cancel_stops_and_cleans_partial()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);

        Assert.True(h.Models.IsDownloadActive);
        Assert.Contains(h.Fp16.Id, h.Models.ActiveDownloadModelId);
        Assert.InRange(h.Models.DownloadProgress, 0.01, 0.99);
        Assert.Contains("ggml-test-fp16.bin", h.Models.DownloadProgressText);
        Assert.False(h.Models.CanRestart);
        var downloadingItem = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
        Assert.True(downloadingItem.IsDownloading);
        Assert.Equal("Downloading", downloadingItem.StatusText);
        Assert.False(downloadingItem.CanDownload);
        Assert.False(downloadingItem.CanActivate);
        Assert.False(downloadingItem.CanDelete);
        Assert.False(downloadingItem.CanRetryDownload);
        Assert.Null(downloadingItem.DownloadError);

        h.Models.CancelDownload();
        var result = await download;

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.False(h.Models.IsDownloadActive);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("cancel", h.Models.DownloadError, StringComparison.OrdinalIgnoreCase);
        Assert.True(h.Models.CanRetryDownload);
        var cancelledItem = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
        Assert.False(cancelledItem.IsDownloading);
        Assert.NotNull(cancelledItem.DownloadError);
        Assert.Contains("cancel", cancelledItem.DownloadError, StringComparison.OrdinalIgnoreCase);
        Assert.True(cancelledItem.CanRetryDownload);
        Assert.False(cancelledItem.CanDownload);
        Assert.False(cancelledItem.CanDelete);
        Assert.False(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.Empty(Directory.Exists(h.Paths.ModelsDirectory)
            ? Directory.GetFiles(h.Paths.ModelsDirectory, "*.part")
            : Array.Empty<string>());
        Assert.True(h.Models.CanRestart);
    }

    [Fact]
    public async Task Failed_download_reports_error_and_retry_on_failed_transcription_model_card_without_duplicate_download()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(h.Fp16.DownloadUrl, _ => throw new HttpRequestException("offline"));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var failed = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, failed.Status);
        var items = h.Models.TranscriptionModels;
        var fp16 = items.Single(i => i.Id == h.Fp16.Id);
        var q8 = items.Single(i => i.Id == h.Q8.Id);
        Assert.NotNull(fp16.DownloadError);
        Assert.Contains("offline", fp16.DownloadError);
        Assert.True(fp16.CanRetryDownload);
        Assert.False(fp16.CanDownload);
        Assert.Null(q8.DownloadError);
        Assert.False(q8.CanRetryDownload);
        Assert.True(q8.CanDownload);

        h.Source.ServeText(h.Fp16.DownloadUrl, h.ContentFor(h.Fp16));
        var retried = await h.Models.RetryDownloadAsync();

        Assert.NotNull(retried);
        Assert.Equal(ModelProvisioningStatus.Installed, retried!.Status);
        var installed = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
        Assert.Null(installed.DownloadError);
        Assert.False(installed.CanRetryDownload);
        Assert.True(installed.IsInstalled);
    }

    [Fact]
    public async Task Failed_download_card_keeps_delete_available_when_partial_file_remains()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        Directory.CreateDirectory(h.Paths.ModelsDirectory);
        File.WriteAllText(h.Q8.LocalPath(h.Paths.ModelsDirectory), "q");
        h.Source.Serve(h.Q8.DownloadUrl, _ => throw new HttpRequestException("offline"));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var failed = await h.Models.DownloadAsync(h.Q8.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, failed.Status);
        var q8 = h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id);
        Assert.True(q8.IsPartial);
        Assert.NotNull(q8.DownloadError);
        Assert.Contains("offline", q8.DownloadError);
        Assert.True(q8.CanRetryDownload);
        Assert.False(q8.CanDownload);
        Assert.True(q8.CanDelete);
    }

    [Fact]
    public async Task Hash_mismatch_is_shown_inline_and_retry_installs()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.ServeText(h.Fp16.DownloadUrl, "abd");
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var failed = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, failed.Status);
        Assert.Equal(ModelProvisioningErrorKind.HashMismatch, failed.Error!.Kind);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("hash mismatch", h.Models.DownloadError, StringComparison.OrdinalIgnoreCase);
        Assert.True(h.Models.CanRetryDownload);
        Assert.False(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.False(h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id).IsInstalled);
        Assert.Equal(new[] { h.Fp16.DownloadUrl }, h.Source.RequestedUrls);

        h.Source.ServeText(h.Fp16.DownloadUrl, h.ContentFor(h.Fp16));
        var retried = await h.Models.RetryDownloadAsync();

        Assert.NotNull(retried);
        Assert.Equal(ModelProvisioningStatus.Installed, retried!.Status);
        Assert.Null(h.Models.DownloadError);
        Assert.False(h.Models.CanRetryDownload);
        Assert.True(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(File.Exists(h.VadArtifact.LocalPath(h.Paths.ModelsDirectory)));
    }

    [Fact]
    public async Task Network_error_is_shown_inline_and_retry_installs()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(h.Fp16.DownloadUrl, _ => throw new HttpRequestException("offline"));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var failed = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, failed.Status);
        Assert.Equal(ModelProvisioningErrorKind.NetworkError, failed.Error!.Kind);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("offline", h.Models.DownloadError);
        Assert.True(h.Models.CanRetryDownload);

        h.Source.ServeText(h.Fp16.DownloadUrl, h.ContentFor(h.Fp16));
        var retried = await h.Models.RetryDownloadAsync();

        Assert.NotNull(retried);
        Assert.Equal(ModelProvisioningStatus.Installed, retried!.Status);
        Assert.Null(h.Models.DownloadError);
        Assert.True(h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id).IsInstalled);
    }

    [Fact]
    public async Task Preflight_insufficient_disk_is_shown_inline_without_network_request()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Disk.FreeBytes = 1;

        var result = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Failed, result.Status);
        Assert.Equal(ModelProvisioningErrorKind.InsufficientDisk, result.Error!.Kind);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("Insufficient disk", h.Models.DownloadError, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(h.Source.RequestedUrls);
        Assert.True(h.Models.CanRetryDownload);
    }

    [Fact]
    public async Task Download_is_rejected_for_non_fitting_or_unknown_model_with_inline_error_and_no_network()
    {
        var hardware = ModelsDiagnosticsTestHarness.SupportedHardware(vramMb: 100);
        using var h = new ModelsDiagnosticsTestHarness(hardware: hardware);

        var disabled = await h.Models.DownloadAsync(h.Fp16.Id);
        var unknown = await h.Models.DownloadAsync("does-not-exist");

        Assert.Equal(ModelProvisioningStatus.Failed, disabled.Status);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Empty(h.Source.RequestedUrls);
        Assert.Equal(ModelProvisioningStatus.Failed, unknown.Status);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Empty(h.Source.RequestedUrls);
    }

    [Fact]
    public async Task Model_installed_but_vad_missing_surfaces_repair_path_that_downloads_only_vad()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.InstallModel(h.Fp16);
        h.Models.Refresh();

        Assert.False(h.Models.IsSileroVadInstalled);
        Assert.True(h.Models.CanRepairVad);
        Assert.NotNull(h.Models.VadRepairMessage);
        Assert.Contains("Silero VAD", h.Models.VadRepairMessage);
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var result = await h.Models.RepairVadAsync();

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.Equal(new[] { h.VadArtifact.DownloadUrl }, h.Source.RequestedUrls);
        Assert.True(h.Models.IsSileroVadInstalled);
        Assert.False(h.Models.CanRepairVad);
        Assert.Null(h.Models.VadRepairMessage);
        Assert.Contains("installed", h.Models.SileroVadStatusText, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(h.VadArtifact.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(h.SetupStates[^1].IsReady);
    }

    [Fact]
    public void Unified_transcription_model_items_combine_catalog_and_installed_state_with_contextual_actions()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.InstallModel(h.Fp16);
        Directory.CreateDirectory(h.Paths.ModelsDirectory);
        File.WriteAllText(h.Q8.LocalPath(h.Paths.ModelsDirectory), "q");
        h.InstallVad();
        h.Models.Refresh();

        var items = h.Models.TranscriptionModels;
        var fp16 = items.Single(i => i.Id == h.Fp16.Id);
        var q8 = items.Single(i => i.Id == h.Q8.Id);

        Assert.Equal("Active", fp16.StatusText);
        Assert.True(fp16.IsInstalled);
        Assert.True(fp16.IsActive);
        Assert.False(fp16.IsPartial);
        Assert.False(fp16.CanDownload);
        Assert.False(fp16.CanActivate);
        Assert.False(fp16.CanDelete);

        Assert.Equal("Partially downloaded", q8.StatusText);
        Assert.False(q8.IsInstalled);
        Assert.True(q8.IsPartial);
        Assert.False(q8.IsActive);
        Assert.True(q8.CanDownload);
        Assert.Equal("Retry download", q8.DownloadButtonText);
        Assert.False(q8.CanActivate);
        Assert.True(q8.CanDelete);

        Assert.True(h.Models.IsSileroVadInstalled);
        Assert.Contains("4 bytes", h.Models.SileroVadStatusText);
    }

    [Fact]
    public void Installed_inactive_transcription_model_offers_use_and_delete_while_non_fitting_transcription_model_hides_use()
    {
        using (var h = new ModelsDiagnosticsTestHarness())
        {
            h.InstallModel(h.Fp16);
            h.InstallModel(h.Q8);
            h.InstallVad();
            h.Models.Refresh();

            var q8 = h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id);

            Assert.True(q8.IsInstalled);
            Assert.False(q8.IsActive);
            Assert.Equal("Installed", q8.StatusText);
            Assert.True(q8.CanActivate);
            Assert.True(q8.CanDelete);
            Assert.False(q8.CanDownload);
        }

        var hardware = ModelsDiagnosticsTestHarness.SupportedHardware(vramMb: 100);
        using (var h = new ModelsDiagnosticsTestHarness(hardware: hardware))
        {
            h.InstallModel(h.Fp16);
            h.InstallModel(h.Q8);
            h.InstallVad();
            h.Models.Refresh();

            var items = h.Models.TranscriptionModels;
            Assert.All(items, item =>
            {
                Assert.False(item.IsEnabled);
                Assert.False(item.CanDownload);
                Assert.False(item.CanActivate);
                Assert.NotNull(item.DisabledReason);
            });
            var q8 = items.Single(i => i.Id == h.Q8.Id);
            Assert.True(q8.IsInstalled);
            Assert.False(q8.IsActive);
            Assert.True(q8.CanDelete);
        }
    }

    [Fact]
    public void Inactive_delete_requires_confirmation_and_active_delete_is_disabled_and_protected()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();

        h.ConfirmResult = false;
        var cancelled = h.Models.DeleteModel(h.Q8.Id);

        Assert.Equal(ModelDeleteStatus.ConfirmationRequired, cancelled.Status);
        Assert.NotEmpty(h.ConfirmMessages);
        Assert.Contains("test-q8", h.ConfirmMessages[^1]);
        Assert.True(File.Exists(h.Q8.LocalPath(h.Paths.ModelsDirectory)));
        Assert.Null(h.Models.DeleteError);

        h.ConfirmResult = true;
        var deleted = h.Models.DeleteModel(h.Q8.Id);

        Assert.Equal(ModelDeleteStatus.Deleted, deleted.Status);
        Assert.False(File.Exists(h.Q8.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(File.Exists(h.VadArtifact.LocalPath(h.Paths.ModelsDirectory)));
        Assert.Null(h.Models.DeleteError);
        Assert.Contains("deleted", h.Models.StatusMessage, StringComparison.OrdinalIgnoreCase);
        var deletedQ8 = h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id);
        Assert.False(deletedQ8.IsInstalled);
        Assert.False(deletedQ8.IsPartial);
        Assert.Equal("Not installed", deletedQ8.StatusText);
        Assert.True(deletedQ8.CanDownload);
        Assert.False(deletedQ8.CanDelete);

        var confirmCount = h.ConfirmMessages.Count;
        var active = h.Models.DeleteModel(h.Fp16.Id);

        Assert.Equal(ModelDeleteStatus.ActiveModelProtected, active.Status);
        Assert.Equal(confirmCount, h.ConfirmMessages.Count);
        Assert.NotNull(h.Models.DeleteError);
        Assert.True(File.Exists(h.Fp16.LocalPath(h.Paths.ModelsDirectory)));
        Assert.True(File.Exists(h.VadArtifact.LocalPath(h.Paths.ModelsDirectory)));
    }

    [Fact]
    public void Switching_active_model_auto_saves_model_file_and_requires_restart_after_backend_load()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();
        var expectedPath = Path.GetFullPath(h.Q8.LocalPath(h.Paths.ModelsDirectory));

        var result = h.Models.ActivateModel(h.Q8.Id);

        Assert.Equal(ModelActivationStatus.Activated, result.Status);
        Assert.True(result.RestartRequired);
        Assert.True(h.Models.RestartRequired);
        Assert.NotNull(h.Models.RestartRequiredMessage);
        Assert.Contains("Restart", h.Models.RestartRequiredMessage);
        Assert.True(h.Models.CanRestart);
        Assert.Null(h.Models.ActivationError);
        Assert.Contains("test-q8", h.Models.ActiveModelText);
        Assert.Equal(expectedPath, h.ReadConfigFile().Model.File);
        Assert.True(h.Models.TranscriptionModels.Single(i => i.Id == h.Q8.Id).IsActive);
        Assert.False(h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id).IsActive);
        Assert.Contains("restart", h.Models.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.True(h.Log.Contains("activated"));
    }

    [Fact]
    public async Task First_run_download_before_backend_load_activates_without_restart_then_post_load_switch_requires_restart()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: false);
        h.Source.ServeText(h.Q8.DownloadUrl, h.ContentFor(h.Q8));
        h.Source.ServeText(h.VadArtifact.DownloadUrl, h.ContentForVad());

        var first = await h.Models.DownloadAsync(h.Q8.Id);

        Assert.Equal(ModelProvisioningStatus.Installed, first.Status);
        Assert.False(h.Models.RestartRequired);
        Assert.Null(h.Models.RestartRequiredMessage);
        Assert.Contains("test-q8", h.Models.ActiveModelText);
        Assert.Equal(Path.GetFullPath(h.Q8.LocalPath(h.Paths.ModelsDirectory)), h.ReadConfigFile().Model.File);
        Assert.True(h.SetupStates[^1].IsReady);

        h.LoadBackend();
        h.Source.ServeText(h.Fp16.DownloadUrl, h.ContentFor(h.Fp16));
        var postLoadDownload = await h.Models.DownloadAsync(h.Fp16.Id);

        Assert.Equal(ModelProvisioningStatus.Installed, postLoadDownload.Status);
        Assert.False(h.Models.RestartRequired);
        Assert.Contains("test-q8", h.Models.ActiveModelText);
        var postLoadFp16 = h.Models.TranscriptionModels.Single(i => i.Id == h.Fp16.Id);
        Assert.True(postLoadFp16.IsInstalled);
        Assert.Equal("Installed", postLoadFp16.StatusText);
        Assert.False(postLoadFp16.IsActive);
        Assert.True(postLoadFp16.CanActivate);
        Assert.True(postLoadFp16.CanDelete);

        var switched = h.Models.ActivateModel(h.Fp16.Id);

        Assert.Equal(ModelActivationStatus.Activated, switched.Status);
        Assert.True(switched.RestartRequired);
        Assert.True(h.Models.RestartRequired);
        Assert.Contains("test-fp16", h.Models.ActiveModelText);
        Assert.Equal(Path.GetFullPath(h.Fp16.LocalPath(h.Paths.ModelsDirectory)), h.ReadConfigFile().Model.File);
    }

    [Fact]
    public void Activating_with_same_key_config_conflict_prompts_and_cancel_leaves_external_value()
    {
        using var h = new ModelsDiagnosticsTestHarness(backendLoaded: true);
        h.InstallModel(h.Fp16);
        h.InstallModel(h.Q8);
        h.InstallVad();
        h.Models.Refresh();
        var externalPath = Path.Combine(h.Paths.ModelsDirectory, "external-same-key.bin");
        File.WriteAllText(
            h.Paths.ConfigPath,
            File.ReadAllText(h.Paths.ConfigPath).Replace(
                Path.GetFullPath(h.Fp16.LocalPath(h.Paths.ModelsDirectory)).Replace("\\", "\\\\"),
                externalPath.Replace("\\", "\\\\")));
        h.ConflictDecision = ConfigConflictDecision.Cancel;

        var result = h.Models.ActivateModel(h.Q8.Id);

        Assert.Equal(ModelActivationStatus.ConfigCancelled, result.Status);
        var conflict = Assert.Single(h.Conflicts);
        Assert.Equal(ConfigField.ModelFile, conflict.Field);
        Assert.NotNull(h.Models.ActivationError);
        Assert.Equal(externalPath, h.ReadConfigFile().Model.File);
        Assert.False(h.Models.RestartRequired);
    }

    [Fact]
    public async Task Restart_action_is_enabled_only_when_idle_and_no_download_and_invokes_coordinator()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        Assert.True(h.Models.CanRestart);

        var requested = h.Models.RestartApp();

        Assert.Equal(RestartStatus.Requested, requested.Status);
        Assert.Equal(1, h.Restart.Calls);
        Assert.Null(h.Models.RestartError);

        h.Session.State = DictationSessionState.Listening;
        Assert.False(h.Models.CanRestart);
        var refused = h.Models.RestartApp();
        Assert.Equal(RestartStatus.RefusedActiveSession, refused.Status);
        Assert.Equal(1, h.Restart.Calls);
        Assert.NotNull(h.Models.RestartError);
        h.Session.State = DictationSessionState.Idle;

        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);
        Assert.False(h.Models.CanRestart);
        var duringDownload = h.Models.RestartApp();
        Assert.NotEqual(RestartStatus.Requested, duringDownload.Status);
        Assert.Equal(1, h.Restart.Calls);
        Assert.NotNull(h.Models.RestartError);
        h.Models.CancelDownload();
        await download;

        h.Restart.ThrowOnRequest = new InvalidOperationException("restart coordinator unavailable");
        Assert.True(h.Models.CanRestart);
        var failed = h.Models.RestartApp();
        Assert.Equal(RestartStatus.Failed, failed.Status);
        Assert.Equal(2, h.Restart.Calls);
        Assert.NotNull(h.Models.RestartError);
        Assert.Contains("unavailable", h.Models.RestartError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Settings_presenter_close_guard_confirms_and_cancels_real_model_download()
    {
        using var h = new ModelsDiagnosticsTestHarness();
        h.Source.Serve(
            h.Fp16.DownloadUrl,
            _ => Task.FromResult<Stream>(new BlockingDownloadStream(h.ContentFor(h.Fp16)[..1])));
        var download = h.Models.DownloadAsync(h.Fp16.Id);
        await WaitUntilAsync(() => h.Models.IsDownloadActive && h.Models.DownloadProgress > 0);
        using var settingsPresenter = new SettingsPresenter(h.Settings, SetupState.Ready, h.Log, h.Models);
        var responses = new Queue<bool>(new[] { false, true });
        var prompts = new List<string>();
        settingsPresenter.Confirm = message =>
        {
            prompts.Add(message);
            return responses.Dequeue();
        };

        Assert.False(settingsPresenter.TryClose());
        Assert.True(h.Models.IsDownloadActive);
        Assert.Contains(prompts, message => message.Contains("download", StringComparison.OrdinalIgnoreCase));

        Assert.True(settingsPresenter.TryClose());
        var result = await download;

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.False(h.Models.IsDownloadActive);
        Assert.NotNull(h.Models.DownloadError);
        Assert.Contains("cancel", h.Models.DownloadError, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (condition())
                return;
            await Task.Delay(10);
        }

        throw new TimeoutException("Timed out waiting for condition.");
    }
}
