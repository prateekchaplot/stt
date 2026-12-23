using System.Reflection;
using Stt.Backend;
using Stt.Config;

namespace Stt.Tests;

public sealed class LocalWhisperBackendTests
{
    private static LocalWhisperBackend CreateMissing(string modelPath, string? vadPath = null)
    {
        var options = new LocalWhisperBackendOptions(
            ModelPath: modelPath,
            Runtime: BackendRuntime.Cuda,
            BeamSize: 1,
            VadThreshold: 0.5,
            VadModelPath: vadPath);
        return new LocalWhisperBackend(options, new RecordingLog());
    }

    [Fact]
    public void Transcription_backend_contract_matches_spec_shape()
    {
        var type = typeof(ITranscriptionBackend);
        Assert.True(type.IsInterface);
        Assert.True(typeof(IDisposable).IsAssignableFrom(type));

        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var method = Assert.Single(methods);
        Assert.Equal("TranscribeAsync", method.Name);
        Assert.Equal(typeof(Task<string>), method.ReturnType);

        var parameters = method.GetParameters();
        Assert.Equal(3, parameters.Length);
        Assert.Equal(typeof(ReadOnlyMemory<float>), parameters[0].ParameterType);
        Assert.Equal(typeof(string), parameters[1].ParameterType);
        Assert.Equal(typeof(CancellationToken), parameters[2].ParameterType);
    }

    [Fact]
    public void Model_load_failure_and_transcription_failure_are_distinct_typed_exceptions()
    {
        Assert.NotEqual(typeof(TranscriptionModelLoadException), typeof(TranscriptionFailedException));
        Assert.False(typeof(TranscriptionFailedException).IsAssignableFrom(typeof(TranscriptionModelLoadException)));
        Assert.False(typeof(TranscriptionModelLoadException).IsAssignableFrom(typeof(TranscriptionFailedException)));
    }

    [Fact]
    public void Vad_model_path_convention_is_sibling_of_configured_model_file()
    {
        var model = Path.Combine(@"C:\Users\example\AppData\Local\stt\models", "ggml-large-v3-turbo.bin");
        Assert.Equal(
            Path.Combine(@"C:\Users\example\AppData\Local\stt\models", "ggml-silero-v6.2.0.bin"),
            VadModelLocator.ForModelFile(model));
    }

    [Fact]
    public void Runtime_mapping_is_explicit_for_cuda_cpu_and_vulkan()
    {
        Assert.Equal(Whisper.net.LibraryLoader.RuntimeLibrary.Cuda12, WhisperRuntimeMap.ToRuntimeLibrary(BackendRuntime.Cuda));
        Assert.Equal(Whisper.net.LibraryLoader.RuntimeLibrary.Cpu, WhisperRuntimeMap.ToRuntimeLibrary(BackendRuntime.Cpu));
        Assert.Equal(Whisper.net.LibraryLoader.RuntimeLibrary.Vulkan, WhisperRuntimeMap.ToRuntimeLibrary(BackendRuntime.Vulkan));
    }

    [Fact]
    public void Construction_does_not_load_model_lazily()
    {
        using var temp = new TempDirectory();
        var backend = CreateMissing(Path.Combine(temp.Path, "nope.bin"));
        Assert.NotNull(backend);
    }

    [Fact]
    public async Task Missing_model_is_a_typed_model_load_failure_and_logs_no_transcript()
    {
        using var temp = new TempDirectory();
        var log = new RecordingLog();
        var options = new LocalWhisperBackendOptions(
            Path.Combine(temp.Path, "missing-model.bin"),
            BackendRuntime.Cuda,
            1,
            0.5,
            Path.Combine(temp.Path, "missing-vad.bin"));
        using var backend = new LocalWhisperBackend(options, log);

        var ex = await Assert.ThrowsAsync<TranscriptionModelLoadException>(() =>
            backend.TranscribeAsync(new ReadOnlyMemory<float>(new float[16000]), null, CancellationToken.None));

        Assert.Contains("model", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(log.Contains("model"));
    }

    [Fact]
    public async Task Preload_with_missing_model_throws_model_load_failure()
    {
        using var temp = new TempDirectory();
        var backend = CreateMissing(Path.Combine(temp.Path, "missing-model.bin"), Path.Combine(temp.Path, "missing-vad.bin"));

        await Assert.ThrowsAsync<TranscriptionModelLoadException>(() => backend.PreloadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Missing_vad_model_surfaces_model_load_failure_not_silent_vad_disable()
    {
        using var temp = new TempDirectory();
        var modelPath = Path.Combine(temp.Path, "ggml-large-v3-turbo.bin");
        await File.WriteAllBytesAsync(modelPath, new byte[] { 0x47, 0x47, 0x55, 0x46 });
        // Deliberately do not create the sibling silero VAD model.
        var log = new RecordingLog();
        var options = new LocalWhisperBackendOptions(modelPath, BackendRuntime.Cuda, 1, 0.5);
        using var backend = new LocalWhisperBackend(options, log);

        var ex = await Assert.ThrowsAsync<TranscriptionModelLoadException>(() =>
            backend.PreloadAsync(CancellationToken.None));

        Assert.Contains("ggml-silero-v6.2.0.bin", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(log.Contains("vad"));
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_operation_cancelled_not_model_failure()
    {
        using var temp = new TempDirectory();
        var backend = CreateMissing(Path.Combine(temp.Path, "missing-model.bin"), Path.Combine(temp.Path, "missing-vad.bin"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Record.ExceptionAsync(() =>
            backend.TranscribeAsync(new ReadOnlyMemory<float>(new float[1600]), null, cts.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(ex);
        Assert.IsNotType<TranscriptionModelLoadException>(ex);
    }

    [Fact]
    public async Task Dispose_prevents_further_transcription_with_object_disposed()
    {
        using var temp = new TempDirectory();
        var backend = CreateMissing(Path.Combine(temp.Path, "missing-model.bin"), Path.Combine(temp.Path, "missing-vad.bin"));
        backend.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            backend.TranscribeAsync(new ReadOnlyMemory<float>(new float[10]), null, CancellationToken.None));
    }
}
