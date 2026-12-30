using Stt.Config;

namespace Stt.Backend;

public static class VadModelLocator
{
    public const string FileName = "ggml-silero-v6.2.0.bin";

    /// <summary>
    /// Hardcoded convention (no new config key): the silero GGML VAD model is a sibling
    /// of the configured model.file, i.e. %LOCALAPPDATA%\murmur\models\ggml-silero-v6.2.0.bin by default.
    /// </summary>
    public static string ForModelFile(string modelPath)
    {
        var directory = Path.GetDirectoryName(modelPath);
        if (string.IsNullOrEmpty(directory))
            directory = ".";
        return Path.Combine(directory, FileName);
    }
}

public sealed record LocalWhisperBackendOptions(
    string ModelPath,
    BackendRuntime Runtime,
    int BeamSize,
    double VadThreshold,
    string? VadModelPath = null)
{
    public string ResolvedVadModelPath => VadModelPath ?? VadModelLocator.ForModelFile(ModelPath);

    public static LocalWhisperBackendOptions FromConfig(AppConfig config) => new(
        ModelPath: config.ResolveModelPath(),
        Runtime: config.Backend.Runtime,
        BeamSize: config.BeamSize,
        VadThreshold: config.Vad.Threshold);
}

public static class WhisperRuntimeMap
{
    public static Whisper.net.LibraryLoader.RuntimeLibrary ToRuntimeLibrary(BackendRuntime runtime) => runtime switch
    {
        BackendRuntime.Cuda => Whisper.net.LibraryLoader.RuntimeLibrary.Cuda12,
        BackendRuntime.Cpu => Whisper.net.LibraryLoader.RuntimeLibrary.Cpu,
        BackendRuntime.Vulkan => Whisper.net.LibraryLoader.RuntimeLibrary.Vulkan,
        _ => throw new ArgumentOutOfRangeException(nameof(runtime), runtime, "Unsupported backend runtime."),
    };
}
