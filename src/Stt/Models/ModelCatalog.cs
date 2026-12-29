using System.Globalization;

namespace Stt.Models;

/// <summary>
/// Accuracy evidence for a Transcription Model. Either measured on a named corpus or
/// explicitly "not measured"; never estimated or fabricated per GPU.
/// </summary>
public sealed record ModelAccuracy(string? Corpus, double? ContentWer)
{
    public const string NotMeasuredText = "not measured";

    public static ModelAccuracy NotMeasured { get; } = new(null, null);

    public static ModelAccuracy Measured(string corpus, double contentWer) => new(corpus, contentWer);

    public bool IsMeasured => ContentWer is not null;

    public string DisplayText => ContentWer is null
        ? NotMeasuredText
        : $"{ShortDisplayText} ({Corpus})";

    public string ShortDisplayText => ContentWer is { } wer
        ? $"{wer.ToString("0.####", CultureInfo.InvariantCulture)} content WER"
        : NotMeasuredText;
}

/// <summary>
/// Reference measurements labelled to the machine and corpus they were taken on.
/// Values are ranges because repeated runs vary slightly.
/// </summary>
public sealed record ReferenceMeasurements(
    string Machine,
    string Corpus,
    double RtfMin,
    double RtfMax,
    double LoadSecondsMin,
    double LoadSecondsMax,
    double? Clip120SecondsMin = null,
    double? Clip120SecondsMax = null,
    double? Clip5Seconds = null)
{
    public string RtfRangeText => string.Equals(RtfMin, RtfMax)
        ? RtfMin.ToString("0.###", CultureInfo.InvariantCulture)
        : RtfMin.ToString("0.###", CultureInfo.InvariantCulture) + "–" +
          RtfMax.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>A pinned, validated Transcription Model catalog entry. No remote catalog fetch.</summary>
public sealed record TranscriptionModelEntry(
    string Id,
    string DisplayName,
    string FileName,
    Uri DownloadUrl,
    long ExactBytes,
    string Sha256,
    int PeakVramMb,
    ReferenceMeasurements Reference,
    ModelAccuracy Accuracy)
{
    public string LocalPath(string modelsDirectory) => Path.Combine(modelsDirectory, FileName);
}

/// <summary>
/// Static catalog pinned in each app release. Entries must pass validation with complete
/// pinned metadata and labelled evidence; adding an unvalidated entry fails validation.
/// </summary>
public sealed class ModelCatalog
{
    public const string DefaultId = "large-v3-turbo-fp16";

    private const string ReferenceMachine = "RTX 4060 Laptop (8 GB VRAM), Intel i7-12650H, 16 GB RAM";

    public static TranscriptionModelEntry Fp16Entry { get; } = new(
        Id: "large-v3-turbo-fp16",
        DisplayName: "large-v3-turbo fp16",
        FileName: "ggml-large-v3-turbo.bin",
        DownloadUrl: new Uri("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin"),
        ExactBytes: 1_624_555_275L,
        Sha256: "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69",
        PeakVramMb: 2994,
        Reference: new ReferenceMeasurements(
            Machine: ReferenceMachine,
            Corpus: "8 TTS clips (5-115 s, 388 s total), stt-measure baseline, greedy fp16, VAD off",
            RtfMin: 0.032,
            RtfMax: 0.034,
            LoadSecondsMin: 4.4,
            LoadSecondsMax: 5.1,
            Clip120SecondsMin: 3.8,
            Clip120SecondsMax: 4.2,
            Clip5Seconds: 0.45),
        Accuracy: ModelAccuracy.Measured(
            "validation acceptance corpus (10 real-mic clips, 447 s; VAD on, Vocabulary prompt on)",
            0.0412));

    public static TranscriptionModelEntry Q8Entry { get; } = new(
        Id: "large-v3-turbo-q8_0",
        DisplayName: "large-v3-turbo q8_0",
        FileName: "ggml-large-v3-turbo-q8_0.bin",
        DownloadUrl: new Uri("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin"),
        ExactBytes: 874_188_075L,
        Sha256: "317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1",
        PeakVramMb: 2312,
        Reference: new ReferenceMeasurements(
            Machine: ReferenceMachine,
            Corpus: "8 TTS clips (5-115 s, 388 s total), stt-measure baseline, greedy q8_0, VAD off",
            RtfMin: 0.032,
            RtfMax: 0.032,
            LoadSecondsMin: 2.7,
            LoadSecondsMax: 2.7,
            Clip120SecondsMin: 3.8,
            Clip120SecondsMax: 3.8,
            Clip5Seconds: 0.45),
        Accuracy: ModelAccuracy.NotMeasured);

    public static IReadOnlyList<TranscriptionModelEntry> PinnedEntries { get; } =
        Array.AsReadOnly(new[] { Fp16Entry, Q8Entry });

    public static ModelCatalog Default { get; } = FromEntries(PinnedEntries);

    private ModelCatalog(IReadOnlyList<TranscriptionModelEntry> entries)
    {
        Entries = entries;
    }

    public IReadOnlyList<TranscriptionModelEntry> Entries { get; }

    public TranscriptionModelEntry DefaultEntry =>
        Entries.First(entry => string.Equals(entry.Id, DefaultId, StringComparison.Ordinal));

    public static ModelCatalog FromEntries(IEnumerable<TranscriptionModelEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var list = entries.ToList();
        ModelCatalogValidator.Validate(list);
        return new ModelCatalog(Array.AsReadOnly(list.ToArray()));
    }

    public bool TryGet(string id, out TranscriptionModelEntry? entry)
    {
        foreach (var candidate in Entries)
        {
            if (string.Equals(candidate.Id, id, StringComparison.Ordinal))
            {
                entry = candidate;
                return true;
            }
        }

        entry = null;
        return false;
    }
}

/// <summary>
/// Validates catalog entries for pinned release evidence. Schema is intentionally reusable
/// for later releases; any entry missing required metadata or labelled evidence is rejected.
/// </summary>
public static class ModelCatalogValidator
{
    public static void Validate(IReadOnlyList<TranscriptionModelEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
            throw new InvalidDataException("Invalid Transcription Model catalog: catalog must contain at least one entry.");

        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var urls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (entry is null)
            {
                errors.Add($"entry[{index}]: entry is null.");
                continue;
            }

            var label = string.IsNullOrWhiteSpace(entry.Id) ? $"entry[{index}]" : $"entry '{entry.Id}'";
            if (string.IsNullOrWhiteSpace(entry.Id))
                errors.Add($"{label}: Id is required.");
            else if (!ids.Add(entry.Id))
                errors.Add($"{label}: duplicate Id.");

            if (string.IsNullOrWhiteSpace(entry.DisplayName))
                errors.Add($"{label}: DisplayName is required.");

            if (string.IsNullOrWhiteSpace(entry.FileName))
            {
                errors.Add($"{label}: FileName is required.");
            }
            else
            {
                if (Path.GetFileName(entry.FileName) != entry.FileName ||
                    entry.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    errors.Add($"{label}: FileName must be a plain file name.");
                }

                if (!fileNames.Add(entry.FileName))
                    errors.Add($"{label}: duplicate FileName.");
            }

            if (entry.DownloadUrl is null ||
                !entry.DownloadUrl.IsAbsoluteUri ||
                !string.Equals(entry.DownloadUrl.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(entry.DownloadUrl.Host))
            {
                errors.Add($"{label}: DownloadUrl must be an absolute HTTPS URL.");
            }
            else if (!urls.Add(entry.DownloadUrl.AbsoluteUri))
            {
                errors.Add($"{label}: duplicate DownloadUrl.");
            }

            if (entry.ExactBytes <= 0)
                errors.Add($"{label}: ExactBytes must be positive.");

            if (entry.Sha256 is null ||
                entry.Sha256.Length != 64 ||
                !entry.Sha256.All(char.IsAsciiHexDigit))
            {
                errors.Add($"{label}: Sha256 must be a 64-character hexadecimal SHA-256.");
            }

            if (entry.PeakVramMb <= 0)
                errors.Add($"{label}: PeakVramMb must be positive.");

            ValidateReference(label, entry.Reference, errors);
            ValidateAccuracy(label, entry.Accuracy, errors);
        }

        if (errors.Count > 0)
            throw new InvalidDataException("Invalid Transcription Model catalog: " + string.Join(" ", errors));
    }

    private static void ValidateReference(string label, ReferenceMeasurements? reference, List<string> errors)
    {
        if (reference is null)
        {
            errors.Add($"{label}: Reference measurements are required.");
            return;
        }

        if (string.IsNullOrWhiteSpace(reference.Machine))
            errors.Add($"{label}: Reference.Machine is required.");
        if (string.IsNullOrWhiteSpace(reference.Corpus))
            errors.Add($"{label}: Reference.Corpus is required.");

        if (!double.IsFinite(reference.RtfMin) || !double.IsFinite(reference.RtfMax) ||
            reference.RtfMin <= 0 || reference.RtfMax <= 0 || reference.RtfMin > reference.RtfMax)
        {
            errors.Add($"{label}: Reference RTF range must be positive and ordered.");
        }

        if (!double.IsFinite(reference.LoadSecondsMin) || !double.IsFinite(reference.LoadSecondsMax) ||
            reference.LoadSecondsMin <= 0 || reference.LoadSecondsMax <= 0 ||
            reference.LoadSecondsMin > reference.LoadSecondsMax)
        {
            errors.Add($"{label}: Reference load-time range must be positive and ordered.");
        }

        if (reference.Clip120SecondsMin is null != reference.Clip120SecondsMax is null)
            errors.Add($"{label}: Reference 120 s clip range must have both bounds.");
        else if (reference.Clip120SecondsMin is { } clip120Min && reference.Clip120SecondsMax is { } clip120Max)
        {
            if (!double.IsFinite(clip120Min) || !double.IsFinite(clip120Max) ||
                clip120Min <= 0 || clip120Max <= 0 || clip120Min > clip120Max)
            {
                errors.Add($"{label}: Reference 120 s clip range must be positive and ordered.");
            }
        }

        if (reference.Clip5Seconds is { } clip5 &&
            (!double.IsFinite(clip5) || clip5 <= 0))
        {
            errors.Add($"{label}: Reference 5 s clip time must be positive.");
        }
    }

    private static void ValidateAccuracy(string label, ModelAccuracy? accuracy, List<string> errors)
    {
        if (accuracy is null)
        {
            errors.Add($"{label}: Accuracy is required (measured with corpus or 'not measured').");
            return;
        }

        if (accuracy.ContentWer is { } wer)
        {
            if (string.IsNullOrWhiteSpace(accuracy.Corpus))
                errors.Add($"{label}: Accuracy.Corpus is required when accuracy is measured.");
            if (!double.IsFinite(wer) || wer < 0 || wer > 1)
                errors.Add($"{label}: Accuracy.ContentWer must be in [0, 1].");
        }
        else if (!string.IsNullOrWhiteSpace(accuracy.Corpus))
        {
            errors.Add($"{label}: Accuracy.Corpus must be empty when accuracy is not measured.");
        }
    }
}
