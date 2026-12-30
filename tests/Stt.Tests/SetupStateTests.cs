using Stt.Backend;
using Stt.Config;
using Stt.Hardware;
using Stt.Settings;

namespace Stt.Tests;

public sealed class SetupStateTests
{
    private static readonly HardwareReport SupportedHardware = new(
        NvidiaGpuName: "Test GPU",
        TotalVramMb: 8192,
        FreeDiskBytes: 100L * 1024 * 1024 * 1024,
        RuntimeStatus: CudaRuntimeStatus.Available,
        MissingRuntimeFiles: Array.Empty<string>(),
        SupportStatus: HardwareSupportStatus.Supported,
        Guidance: string.Empty);

    private static readonly HardwareReport UnsupportedHardware = new(
        NvidiaGpuName: null,
        TotalVramMb: null,
        FreeDiskBytes: 100L * 1024 * 1024 * 1024,
        RuntimeStatus: CudaRuntimeStatus.Missing,
        MissingRuntimeFiles: CudaRuntimeFiles.Required,
        SupportStatus: HardwareSupportStatus.UnsupportedNoNvidiaGpu,
        Guidance: HardwareDetector.NoNvidiaGpuGuidance);

    private static AppConfig ConfigForModel(string modelPath) =>
        AppConfig.Defaults with { Model = new ModelConfig { File = modelPath } };

    private static (string ModelPath, string VadPath) CreateModelAndVad(TempDirectory temp)
    {
        var modelsDir = Path.Combine(temp.Path, "models");
        Directory.CreateDirectory(modelsDir);
        var modelPath = Path.Combine(modelsDir, "ggml-large-v3-turbo.bin");
        var vadPath = VadModelLocator.ForModelFile(modelPath);
        File.WriteAllBytes(modelPath, new byte[] { 1 });
        File.WriteAllBytes(vadPath, new byte[] { 2 });
        return (modelPath, vadPath);
    }

    [Fact]
    public void Setup_is_ready_when_model_vad_and_hardware_are_present()
    {
        using var temp = new TempDirectory();
        var (modelPath, vadPath) = CreateModelAndVad(temp);
        Assert.Equal(vadPath, VadModelLocator.ForModelFile(modelPath));

        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), vadPath, SupportedHardware);

        Assert.True(state.IsReady);
        Assert.False(state.IsBlocked);
        Assert.False(state.IsSetupRequired);
        Assert.Null(state.Message);
    }

    [Fact]
    public void Setup_is_required_when_active_model_is_missing()
    {
        using var temp = new TempDirectory();
        var modelsDir = Path.Combine(temp.Path, "models");
        Directory.CreateDirectory(modelsDir);
        var modelPath = Path.Combine(modelsDir, "missing.bin");
        var vadPath = Path.Combine(modelsDir, "ggml-silero-v6.2.0.bin");
        File.WriteAllBytes(vadPath, new byte[] { 2 });

        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), vadPath, SupportedHardware);

        Assert.True(state.ModelMissing);
        Assert.False(state.VadMissing);
        Assert.True(state.IsSetupRequired);
        Assert.True(state.IsBlocked);
        Assert.Contains("Transcription Model", state.Message);
        Assert.Contains("Open Models to download one.", state.Message);
        Assert.DoesNotContain("Models & Diagnostics", state.Message);
    }

    [Fact]
    public void Setup_is_required_when_silero_vad_is_missing()
    {
        using var temp = new TempDirectory();
        var modelsDir = Path.Combine(temp.Path, "models");
        Directory.CreateDirectory(modelsDir);
        var modelPath = Path.Combine(modelsDir, "ggml-large-v3-turbo.bin");
        var vadPath = VadModelLocator.ForModelFile(modelPath);
        File.WriteAllBytes(modelPath, new byte[] { 1 });

        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, SupportedHardware);

        Assert.False(state.ModelMissing);
        Assert.True(state.VadMissing);
        Assert.True(state.IsSetupRequired);
        Assert.Contains("Silero VAD", state.Message);
        Assert.Contains("Open Models to download a Transcription Model.", state.Message);
        Assert.DoesNotContain("Models & Diagnostics", state.Message);
    }

    [Fact]
    public void Setup_marks_missing_both_artifacts_with_combined_message()
    {
        using var temp = new TempDirectory();
        var modelPath = Path.Combine(temp.Path, "missing.bin");
        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, SupportedHardware);

        Assert.True(state.ModelMissing);
        Assert.True(state.VadMissing);
        Assert.Contains("Transcription Model", state.Message);
        Assert.Contains("Silero VAD", state.Message);
        Assert.Contains("Open Models to download them.", state.Message);
        Assert.DoesNotContain("Models & Diagnostics", state.Message);
    }

    [Fact]
    public void Setup_marks_unsupported_hardware_and_carries_guidance()
    {
        using var temp = new TempDirectory();
        var (modelPath, _) = CreateModelAndVad(temp);

        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, UnsupportedHardware);

        Assert.True(state.HardwareUnsupported);
        Assert.True(state.IsBlocked);
        Assert.False(state.IsSetupRequired);
        Assert.Equal(HardwareDetector.NoNvidiaGpuGuidance, state.Message);
    }

    [Fact]
    public void Setup_gate_blocks_toggle_with_not_set_up_message_until_ready()
    {
        using var temp = new TempDirectory();
        var (modelPath, _) = CreateModelAndVad(temp);
        var missing = SetupStateEvaluator.Evaluate(ConfigForModel(Path.Combine(temp.Path, "missing.bin")), null, SupportedHardware);
        var gate = new SetupGate(missing);

        Assert.True(gate.IsBlocked);
        Assert.True(gate.ShouldBlockToggle);
        Assert.Equal("not set up — open Settings", gate.ToggleRefusalMessage);

        var ready = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, SupportedHardware);
        gate.Update(ready);

        Assert.False(gate.IsBlocked);
        Assert.False(gate.ShouldBlockToggle);
        Assert.Equal(ready, gate.State);
    }

    [Fact]
    public void Setup_toggle_gate_sets_failed_tray_state_and_not_set_up_notification()
    {
        using var temp = new TempDirectory();
        var (modelPath, _) = CreateModelAndVad(temp);
        var missing = SetupStateEvaluator.Evaluate(ConfigForModel(Path.Combine(temp.Path, "missing.bin")), null, SupportedHardware);
        var gate = new SetupGate(missing);
        var blocker = new SetupToggleGate(gate);
        var feedback = new FakeFeedback();

        Assert.True(blocker.TryBlock(feedback));

        Assert.Equal(new[] { Stt.Sessions.DictationSessionState.Failed }, feedback.States);
        var notification = Assert.Single(feedback.Notifications);
        Assert.Equal("Murmur", notification.Title);
        Assert.Equal("not set up — open Settings", notification.Message);
        Assert.Equal(Stt.Sessions.SessionNotificationSeverity.Warning, notification.Severity);

        gate.Update(SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, SupportedHardware));
        Assert.False(blocker.TryBlock(feedback));
    }

    [Fact]
    public void Setup_gate_blocks_toggle_for_unsupported_hardware()
    {
        using var temp = new TempDirectory();
        var (modelPath, _) = CreateModelAndVad(temp);
        var state = SetupStateEvaluator.Evaluate(ConfigForModel(modelPath), null, UnsupportedHardware);
        var gate = new SetupGate(state);

        Assert.True(gate.ShouldBlockToggle);
        Assert.Equal("not set up — open Settings", gate.ToggleRefusalMessage);
    }
}
