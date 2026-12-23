namespace Stt.Config;

public enum BackendRuntime
{
    Cuda,
    Cpu,
    Vulkan,
}

public sealed record SilenceConfig
{
    public double TimeoutSeconds { get; init; } = 3;

    public double RmsThreshold { get; init; } = 0.01;
}

public sealed record ModelConfig
{
    public string File { get; init; } = AppConfig.DefaultModelFile;
}

public sealed record VadConfig
{
    public double Threshold { get; init; } = 0.5;
}

public sealed record BackendConfig
{
    public BackendRuntime Runtime { get; init; } = BackendRuntime.Cuda;
}

public sealed record AppConfig
{
    public const string DefaultHotkey = "Ctrl+Alt+D";
    public const string DefaultModelFile = @"%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin";

    public required HotkeyGesture Hotkey { get; init; }

    public int BeamSize { get; init; } = 1;

    public SilenceConfig Silence { get; init; } = new();

    public ModelConfig Model { get; init; } = new();

    public VadConfig Vad { get; init; } = new();

    public BackendConfig Backend { get; init; } = new();

    public bool Autostart { get; init; } = true;

    public static AppConfig Defaults { get; } = new()
    {
        Hotkey = HotkeyGesture.Parse(DefaultHotkey),
        BeamSize = 1,
        Silence = new SilenceConfig(),
        Model = new ModelConfig(),
        Vad = new VadConfig(),
        Backend = new BackendConfig(),
        Autostart = true,
    };

    public string ResolveModelPath() => PathExpansion.Expand(Model.File);
}
