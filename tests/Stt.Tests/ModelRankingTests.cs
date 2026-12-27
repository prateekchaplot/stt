using Stt.Formatting;
using Stt.Hardware;
using Stt.Models;

namespace Stt.Tests;

public sealed class ModelRankingTests
{
    private const long PlentyOfDisk = 100_000_000_000L;
    private const int Rtx4060VramMb = 8188;

    [Fact]
    public void Both_models_fit_and_fp16_is_recommended_as_highest_measured_accuracy()
    {
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(Rtx4060VramMb, PlentyOfDisk));

        var fp16 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-fp16");
        var q8 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-q8_0");

        Assert.True(fp16.IsEnabled);
        Assert.Equal(ModelAvailability.Available, fp16.Availability);
        Assert.Null(fp16.DisabledReason);
        Assert.True(fp16.IsRecommended);
        Assert.True(q8.IsEnabled);
        Assert.Equal(ModelAvailability.Available, q8.Availability);
        Assert.Null(q8.DisabledReason);
        Assert.False(q8.IsRecommended);
        Assert.Equal("large-v3-turbo-fp16", ranking.Recommended!.Id);
        Assert.Null(ranking.Guidance);
    }

    [Fact]
    public void Fp16_disabled_for_vram_and_q8_recommended_when_only_q8_fits()
    {
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(2600, PlentyOfDisk));

        var fp16 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-fp16");
        var q8 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-q8_0");

        Assert.False(fp16.IsEnabled);
        Assert.Equal(ModelAvailability.InsufficientVram, fp16.Availability);
        Assert.Contains("VRAM", fp16.DisabledReason);
        Assert.True(q8.IsEnabled);
        Assert.True(q8.IsRecommended);
        Assert.Equal("large-v3-turbo-q8_0", ranking.Recommended!.Id);
        Assert.Null(ranking.Guidance);
    }

    [Fact]
    public void Fp16_disabled_for_disk_and_q8_recommended_when_only_q8_fits()
    {
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(Rtx4060VramMb, 1_000_000_000L));

        var fp16 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-fp16");
        var q8 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-q8_0");

        Assert.False(fp16.IsEnabled);
        Assert.Equal(ModelAvailability.InsufficientDisk, fp16.Availability);
        Assert.Contains("disk", fp16.DisabledReason, StringComparison.OrdinalIgnoreCase);
        Assert.True(q8.IsEnabled);
        Assert.True(q8.IsRecommended);
        Assert.Equal("large-v3-turbo-q8_0", ranking.Recommended!.Id);
    }

    [Fact]
    public void Model_that_exceeds_both_vram_and_disk_reports_both_reasons()
    {
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(2500, 1_000_000_000L));

        var fp16 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-fp16");
        var q8 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-q8_0");

        Assert.False(fp16.IsEnabled);
        Assert.Equal(ModelAvailability.InsufficientVramAndDisk, fp16.Availability);
        Assert.Contains("VRAM", fp16.DisabledReason);
        Assert.Contains("disk", fp16.DisabledReason, StringComparison.OrdinalIgnoreCase);
        Assert.True(q8.IsEnabled);
        Assert.True(q8.IsRecommended);
    }

    [Fact]
    public void Insufficient_vram_reason_states_requirement_without_detected_vram()
    {
        const int detectedVramMb = 2777;
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(detectedVramMb, 987_654_321_000L));

        var fp16 = ranking.Models.Single(m => m.Model.Id == "large-v3-turbo-fp16");

        Assert.Equal(ModelAvailability.InsufficientVram, fp16.Availability);
        Assert.Contains("Needs 2,994 MB VRAM", fp16.DisabledReason);
        Assert.DoesNotContain("2,777", fp16.DisabledReason);
        Assert.DoesNotContain("detected", fp16.DisabledReason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("987.65 GB", fp16.DisabledReason);
        Assert.All(ranking.Models, fit =>
        {
            if (fit.DisabledReason is not null)
            {
                Assert.DoesNotContain("2,777", fit.DisabledReason);
                Assert.DoesNotContain("987.65 GB", fit.DisabledReason);
            }
        });
    }

    [Fact]
    public void Insufficient_disk_reason_states_requirement_including_vad_without_detected_disk()
    {
        const long detectedFreeDiskBytes = 1_234_567_890L;
        var fp16Entry = ModelCatalog.Fp16Entry;
        var requiredDiskBytes = fp16Entry.ExactBytes + SileroVadArtifact.ExactBytes;
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(4444, detectedFreeDiskBytes));

        var fp16 = ranking.Models.Single(m => m.Model.Id == fp16Entry.Id);

        Assert.Equal(ModelAvailability.InsufficientDisk, fp16.Availability);
        Assert.Contains($"Needs {ByteSizeFormatter.FormatBytes(requiredDiskBytes)} free disk", fp16.DisabledReason);
        Assert.Contains("Silero VAD", fp16.DisabledReason);
        Assert.DoesNotContain(ByteSizeFormatter.FormatBytes(detectedFreeDiskBytes), fp16.DisabledReason);
        Assert.DoesNotContain("available", fp16.DisabledReason, StringComparison.OrdinalIgnoreCase);
        Assert.All(ranking.Models, fit =>
        {
            if (fit.DisabledReason is not null)
            {
                Assert.DoesNotContain(ByteSizeFormatter.FormatBytes(detectedFreeDiskBytes), fit.DisabledReason);
                Assert.DoesNotContain("4,444", fit.DisabledReason);
            }
        });
    }

    [Fact]
    public void Combined_vram_and_disk_reason_states_both_requirements_without_detected_values()
    {
        const int detectedVramMb = 2777;
        const long detectedFreeDiskBytes = 1_234_567_890L;
        var fp16Entry = ModelCatalog.Fp16Entry;
        var requiredDiskBytes = fp16Entry.ExactBytes + SileroVadArtifact.ExactBytes;
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(detectedVramMb, detectedFreeDiskBytes));

        var fp16 = ranking.Models.Single(m => m.Model.Id == fp16Entry.Id);

        Assert.Equal(ModelAvailability.InsufficientVramAndDisk, fp16.Availability);
        Assert.Contains("Needs 2,994 MB VRAM", fp16.DisabledReason);
        Assert.Contains($"Needs 2,994 MB VRAM and {ByteSizeFormatter.FormatBytes(requiredDiskBytes)} free disk", fp16.DisabledReason);
        Assert.Contains("Silero VAD", fp16.DisabledReason);
        Assert.DoesNotContain("2,777", fp16.DisabledReason);
        Assert.DoesNotContain(ByteSizeFormatter.FormatBytes(detectedFreeDiskBytes), fp16.DisabledReason);
        Assert.All(ranking.Models, fit =>
        {
            if (fit.DisabledReason is not null)
            {
                Assert.DoesNotContain("2,777", fit.DisabledReason);
                Assert.DoesNotContain(ByteSizeFormatter.FormatBytes(detectedFreeDiskBytes), fit.DisabledReason);
            }
        });
    }

    [Fact]
    public void No_fitting_model_disables_all_entries_and_returns_no_recommendation()
    {
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(2048, 100_000_000L));

        Assert.All(ranking.Models, fit =>
        {
            Assert.False(fit.IsEnabled);
            Assert.Equal(ModelAvailability.InsufficientVramAndDisk, fit.Availability);
            Assert.False(fit.IsRecommended);
            Assert.NotNull(fit.DisabledReason);
        });
        Assert.Null(ranking.Recommended);
        Assert.False(string.IsNullOrWhiteSpace(ranking.Guidance));
    }

    [Fact]
    public void Exact_vram_and_disk_boundaries_count_as_fitting()
    {
        var fp16 = ModelCatalog.Fp16Entry;
        var requiredDisk = fp16.ExactBytes + SileroVadArtifact.ExactBytes;
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(fp16.PeakVramMb, requiredDisk));

        Assert.True(ranking.Models.Single(m => m.Model.Id == fp16.Id).IsEnabled);
        Assert.Equal(fp16.Id, ranking.Recommended!.Id);
    }

    [Fact]
    public void Disk_fit_includes_silero_vad_bytes()
    {
        var fp16 = ModelCatalog.Fp16Entry;
        var ranking = ModelCatalogRanker.Rank(
            ModelCatalog.Default,
            SupportedHardware(Rtx4060VramMb, fp16.ExactBytes + SileroVadArtifact.ExactBytes - 1));

        var fit = ranking.Models.Single(m => m.Model.Id == fp16.Id);

        Assert.False(fit.IsEnabled);
        Assert.Equal(ModelAvailability.InsufficientDisk, fit.Availability);
        Assert.Contains("Silero VAD", fit.DisabledReason);
    }

    [Fact]
    public void Unsupported_hardware_disables_all_models_returns_no_recommendation_and_exposes_guidance()
    {
        foreach (var (status, runtimeStatus, missing, guidance) in new[]
                 {
                     (HardwareSupportStatus.UnsupportedNoNvidiaGpu, CudaRuntimeStatus.Available,
                         (IReadOnlyList<string>)Array.Empty<string>(), "No NVIDIA GPU detected."),
                     (HardwareSupportStatus.UnsupportedCudaRuntimeMissing, CudaRuntimeStatus.Missing,
                         new[] { "cudart64_12.dll" }, "Bundled CUDA 12 runtime is incomplete."),
                 })
        {
            var hardware = new HardwareReport(
                NvidiaGpuName: status == HardwareSupportStatus.UnsupportedNoNvidiaGpu ? null : "RTX 4060 Laptop",
                TotalVramMb: status == HardwareSupportStatus.UnsupportedNoNvidiaGpu ? null : 8188,
                FreeDiskBytes: PlentyOfDisk,
                RuntimeStatus: runtimeStatus,
                MissingRuntimeFiles: missing,
                SupportStatus: status,
                Guidance: guidance);

            var ranking = ModelCatalogRanker.Rank(ModelCatalog.Default, hardware);

            Assert.Equal(guidance, ranking.Guidance);
            Assert.Null(ranking.Recommended);
            Assert.All(ranking.Models, fit =>
            {
                Assert.False(fit.IsEnabled);
                Assert.Equal(ModelAvailability.UnsupportedHardware, fit.Availability);
                Assert.False(fit.IsRecommended);
                Assert.NotNull(fit.DisabledReason);
            });
        }
    }

    [Fact]
    public void Recommendation_prefers_highest_measured_accuracy_over_catalog_order()
    {
        var fp16 = ModelCatalog.Fp16Entry;
        var better = fp16 with
        {
            Id = "future-better",
            DisplayName = "future better",
            FileName = "ggml-future-better.bin",
            DownloadUrl = new Uri("https://example.com/ggml-future-better.bin"),
            Sha256 = new string('b', 64),
            Accuracy = ModelAccuracy.Measured("validation corpus", 0.0300),
        };
        var catalog = ModelCatalog.FromEntries(new[] { ModelCatalog.Q8Entry, fp16, better });

        var ranking = ModelCatalogRanker.Rank(catalog, SupportedHardware(Rtx4060VramMb, PlentyOfDisk));

        Assert.Equal("future-better", ranking.Recommended!.Id);
        var recommended = ranking.Models.Single(m => m.IsRecommended);
        Assert.Equal("future-better", recommended.Model.Id);
    }

    [Fact]
    public void Measured_model_wins_over_earlier_unmeasured_model()
    {
        var reordered = ModelCatalog.FromEntries(new[]
        {
            ModelCatalog.Q8Entry,
            ModelCatalog.Fp16Entry,
        });

        var ranking = ModelCatalogRanker.Rank(reordered, SupportedHardware(Rtx4060VramMb, PlentyOfDisk));

        Assert.Equal("large-v3-turbo-fp16", ranking.Recommended!.Id);
    }

    private static HardwareReport SupportedHardware(int totalVramMb, long freeDiskBytes) => new(
        NvidiaGpuName: "NVIDIA GeForce RTX 4060 Laptop GPU",
        TotalVramMb: totalVramMb,
        FreeDiskBytes: freeDiskBytes,
        RuntimeStatus: CudaRuntimeStatus.Available,
        MissingRuntimeFiles: Array.Empty<string>(),
        SupportStatus: HardwareSupportStatus.Supported,
        Guidance: string.Empty);
}
