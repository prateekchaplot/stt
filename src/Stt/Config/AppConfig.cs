namespace Stt.Config;

public enum BackendRuntime
{
    Cuda,
    Cpu,
    Vulkan,
}

public sealed record SilenceConfig
{
    public double TimeoutSeconds { get; init; } = AppConfig.DefaultSilenceTimeoutSeconds;

    public double RmsThreshold { get; init; } = AppConfig.DefaultSilenceRmsThreshold;
}

public sealed record ModelConfig
{
    public string File { get; init; } = AppConfig.DefaultModelFile;
}

public sealed record VadConfig
{
    public double Threshold { get; init; } = AppConfig.DefaultVadThreshold;
}

public sealed record BackendConfig
{
    public BackendRuntime Runtime { get; init; } = AppConfig.DefaultRuntime;
}

public sealed record AppConfig
{
    public const string DefaultHotkey = "Ctrl+Alt+D";
    public const int DefaultBeamSize = 1;
    public const double DefaultSilenceTimeoutSeconds = 3;
    public const double DefaultSilenceRmsThreshold = 0.01;
    public const string DefaultModelFile = @"%LOCALAPPDATA%\murmur\models\ggml-large-v3-turbo.bin";
    public const double DefaultVadThreshold = 0.5;
    public const BackendRuntime DefaultRuntime = BackendRuntime.Cuda;
    public const bool DefaultAutostart = true;

    public required HotkeyGesture Hotkey { get; init; }

    public int BeamSize { get; init; } = DefaultBeamSize;

    public SilenceConfig Silence { get; init; } = new();

    public ModelConfig Model { get; init; } = new();

    public VadConfig Vad { get; init; } = new();

    public BackendConfig Backend { get; init; } = new();

    public bool Autostart { get; init; } = DefaultAutostart;

    public static AppConfig Defaults { get; } = new()
    {
        Hotkey = HotkeyGesture.Parse(DefaultHotkey),
        BeamSize = DefaultBeamSize,
        Silence = new SilenceConfig(),
        Model = new ModelConfig(),
        Vad = new VadConfig(),
        Backend = new BackendConfig(),
        Autostart = DefaultAutostart,
    };

    public static string RuntimeName(BackendRuntime runtime) => runtime switch
    {
        BackendRuntime.Cuda => "cuda",
        BackendRuntime.Cpu => "cpu",
        BackendRuntime.Vulkan => "vulkan",
        _ => runtime.ToString().ToLowerInvariant(),
    };

    public string ResolveModelPath() => PathExpansion.Expand(Model.File);
}
