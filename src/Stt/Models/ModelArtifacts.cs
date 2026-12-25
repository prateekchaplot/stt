using Stt.Backend;

namespace Stt.Models;

/// <summary>A downloadable, hash-pinned artifact stored directly in the models directory.</summary>
public sealed record ModelArtifact(
    string Id,
    string DisplayName,
    string FileName,
    Uri DownloadUrl,
    long ExactBytes,
    string Sha256)
{
    public string LocalPath(string modelsDirectory) => Path.Combine(modelsDirectory, FileName);

    public string PartialPath(string modelsDirectory) => LocalPath(modelsDirectory) + ".part";

    public static ModelArtifact FromEntry(TranscriptionModelEntry entry) => new(
        entry.Id,
        entry.DisplayName,
        entry.FileName,
        entry.DownloadUrl,
        entry.ExactBytes,
        entry.Sha256);
}

/// <summary>
/// Pinned Silero VAD artifact from v1 spec §3.5. It is a shared sibling of every installed
/// Transcription Model in the models directory; there is no config key for it.
/// </summary>
public static class SileroVadArtifact
{
    public const string Id = "silero-vad";
    public const string FileName = VadModelLocator.FileName;
    public const long ExactBytes = 885_098;
    public const string Sha256 = "2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987";

    public static Uri DownloadUrl { get; } = new(
        "https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin");

    public static ModelArtifact Artifact { get; } = new(
        Id,
        "Silero VAD",
        FileName,
        DownloadUrl,
        ExactBytes,
        Sha256);
}
