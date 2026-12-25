using Stt.Models;

namespace Stt.Tests;

public sealed class ModelCatalogTests
{
    [Fact]
    public void Default_catalog_pins_exactly_two_validated_entries_with_fp16_as_default()
    {
        var catalog = ModelCatalog.Default;

        Assert.Equal(2, catalog.Entries.Count);
        Assert.Equal(new[] { "large-v3-turbo-fp16", "large-v3-turbo-q8_0" }, catalog.Entries.Select(e => e.Id));
        Assert.Equal("large-v3-turbo-fp16", catalog.DefaultEntry.Id);
        Assert.Equal("large-v3-turbo-fp16", ModelCatalog.DefaultId);
    }

    [Fact]
    public void Fp16_entry_pins_url_bytes_sha_display_vram_reference_and_validation_accuracy()
    {
        var entry = ModelCatalog.Default.Entries[0];

        Assert.Equal("large-v3-turbo fp16", entry.DisplayName);
        Assert.Equal("ggml-large-v3-turbo.bin", entry.FileName);
        Assert.Equal(
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin",
            entry.DownloadUrl.AbsoluteUri);
        Assert.Equal(1_624_555_275L, entry.ExactBytes);
        Assert.Equal("1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69", entry.Sha256);
        Assert.Equal(2994, entry.PeakVramMb);

        Assert.Contains("RTX 4060 Laptop", entry.Reference.Machine);
        Assert.False(string.IsNullOrWhiteSpace(entry.Reference.Corpus));
        Assert.Equal(0.032, entry.Reference.RtfMin, 3);
        Assert.Equal(0.034, entry.Reference.RtfMax, 3);
        Assert.Equal(4.4, entry.Reference.LoadSecondsMin, 3);
        Assert.Equal(5.1, entry.Reference.LoadSecondsMax, 3);
        Assert.Equal(3.8, entry.Reference.Clip120SecondsMin!.Value, 3);
        Assert.Equal(4.2, entry.Reference.Clip120SecondsMax!.Value, 3);
        Assert.Equal(0.45, entry.Reference.Clip5Seconds!.Value, 3);

        Assert.True(entry.Accuracy.IsMeasured);
        Assert.Equal(0.0412, entry.Accuracy.ContentWer!.Value, 4);
        Assert.Contains("validation", entry.Accuracy.Corpus!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0.0412", entry.Accuracy.DisplayText);
    }

    [Fact]
    public void Q8_entry_pins_url_bytes_sha_display_vram_reference_and_marks_accuracy_not_measured()
    {
        var entry = ModelCatalog.Default.Entries[1];

        Assert.Equal("large-v3-turbo q8_0", entry.DisplayName);
        Assert.Equal("ggml-large-v3-turbo-q8_0.bin", entry.FileName);
        Assert.Equal(
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin",
            entry.DownloadUrl.AbsoluteUri);
        Assert.Equal(874_188_075L, entry.ExactBytes);
        Assert.Equal("317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1", entry.Sha256);
        Assert.Equal(2312, entry.PeakVramMb);

        Assert.Contains("RTX 4060 Laptop", entry.Reference.Machine);
        Assert.False(string.IsNullOrWhiteSpace(entry.Reference.Corpus));
        Assert.Equal(0.032, entry.Reference.RtfMin, 3);
        Assert.Equal(0.032, entry.Reference.RtfMax, 3);
        Assert.Equal(2.7, entry.Reference.LoadSecondsMin, 3);
        Assert.Equal(2.7, entry.Reference.LoadSecondsMax, 3);

        Assert.False(entry.Accuracy.IsMeasured);
        Assert.Null(entry.Accuracy.ContentWer);
        Assert.Null(entry.Accuracy.Corpus);
        Assert.Equal("not measured", entry.Accuracy.DisplayText);
    }

    [Fact]
    public void Every_pinned_entry_uses_https_and_has_complete_metadata()
    {
        Assert.All(ModelCatalog.Default.Entries, entry =>
        {
            Assert.Equal(Uri.UriSchemeHttps, entry.DownloadUrl.Scheme);
            Assert.True(entry.ExactBytes > 0);
            Assert.Equal(64, entry.Sha256.Length);
            Assert.True(entry.PeakVramMb > 0);
            Assert.False(string.IsNullOrWhiteSpace(entry.DisplayName));
            Assert.Contains("RTX 4060 Laptop", entry.Reference.Machine);
            Assert.NotEmpty(entry.Reference.Corpus);
        });
    }

    [Fact]
    public void A_future_fully_measured_entry_is_accepted_by_the_extensible_schema()
    {
        var current = ModelCatalog.Default.Entries[0];
        var extra = current with
        {
            Id = "future-large-v3-turbo-fp8",
            DisplayName = "future large-v3-turbo fp8",
            FileName = "ggml-future.bin",
            DownloadUrl = new Uri("https://example.com/models/ggml-future.bin"),
            Sha256 = new string('a', 64),
            Accuracy = ModelAccuracy.Measured("validation acceptance corpus", 0.0400),
        };

        var catalog = ModelCatalog.FromEntries(ModelCatalog.Default.Entries.Append(extra));

        Assert.Equal(3, catalog.Entries.Count);
        Assert.True(catalog.TryGet(extra.Id, out var found));
        Assert.Same(extra, found);
    }

    [Fact]
    public void Adding_an_unvalidated_entry_missing_measurements_fails_catalog_validation()
    {
        var q5 = new TranscriptionModelEntry(
            Id: "large-v3-turbo-q5_0",
            DisplayName: "large-v3-turbo q5_0",
            FileName: "ggml-large-v3-turbo-q5_0.bin",
            DownloadUrl: new Uri("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin"),
            ExactBytes: 574_041_195L,
            Sha256: "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2",
            PeakVramMb: 0,
            Reference: new ReferenceMeasurements("", "", 0, 0, 0, 0),
            Accuracy: ModelAccuracy.NotMeasured);

        var ex = Assert.Throws<InvalidDataException>(() =>
            ModelCatalog.FromEntries(ModelCatalog.Default.Entries.Append(q5)));
        Assert.Contains("large-v3-turbo-q5_0", ex.Message);
    }

    [Fact]
    public void Invalid_required_metadata_is_rejected()
    {
        var valid = ModelCatalog.Default.Entries[0];
        var invalidEntries = new[]
        {
            valid with { DisplayName = " " },
            valid with { FileName = "sub/ggml.bin" },
            valid with { DownloadUrl = new Uri("http://example.com/ggml.bin") },
            valid with { ExactBytes = 0 },
            valid with { Sha256 = "not-a-sha256" },
            valid with { Sha256 = new string('a', 63) },
            valid with { PeakVramMb = 0 },
            valid with { Reference = valid.Reference with { Machine = "" } },
            valid with { Reference = valid.Reference with { Corpus = "" } },
            valid with { Reference = valid.Reference with { RtfMin = 0 } },
            valid with { Reference = valid.Reference with { RtfMin = 0.05, RtfMax = 0.04 } },
            valid with { Reference = valid.Reference with { LoadSecondsMin = 0 } },
            valid with { Reference = valid.Reference with { LoadSecondsMax = 4.0, LoadSecondsMin = 5.0 } },
            valid with { Accuracy = new ModelAccuracy(null, 0.05) },
            valid with { Accuracy = new ModelAccuracy("validation corpus", 1.5) },
            valid with { Accuracy = ModelAccuracy.NotMeasured with { Corpus = "validation corpus" } },
        };

        foreach (var invalid in invalidEntries)
        {
            Assert.Throws<InvalidDataException>(() =>
                ModelCatalog.FromEntries(new[] { invalid }));
        }
    }

    [Fact]
    public void Duplicate_ids_filenames_or_download_urls_are_rejected()
    {
        var fp16 = ModelCatalog.Default.Entries[0];
        var q8 = ModelCatalog.Default.Entries[1];

        Assert.Throws<InvalidDataException>(() =>
            ModelCatalog.FromEntries(new[] { fp16, q8 with { Id = fp16.Id } }));
        Assert.Throws<InvalidDataException>(() =>
            ModelCatalog.FromEntries(new[] { fp16, q8 with { FileName = fp16.FileName } }));
        Assert.Throws<InvalidDataException>(() =>
            ModelCatalog.FromEntries(new[] { fp16, q8 with { DownloadUrl = fp16.DownloadUrl } }));
        Assert.Throws<InvalidDataException>(() => ModelCatalog.FromEntries(Array.Empty<TranscriptionModelEntry>()));
    }
}
