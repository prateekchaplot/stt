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
    public void Shipped_runtime_packages_deploy_cpu_cuda12_and_vulkan_windows_natives()
    {
        var root = AppContext.BaseDirectory;
        foreach (var relative in new[]
                 {
                     Path.Combine("runtimes", "win-x64", "whisper.dll"),
                     Path.Combine("runtimes", "cuda12", "win-x64", "whisper.dll"),
                     Path.Combine("runtimes", "vulkan", "win-x64", "whisper.dll"),
                 })
        {
            Assert.True(File.Exists(Path.Combine(root, relative)), $"missing shipped runtime native: {relative}");
        }
    }

    [Fact]
    public void Runtime_pin_sets_only_requested_runtime_and_rejects_mismatch_without_fallback()
    {
        var originalOrder = Whisper.net.LibraryLoader.RuntimeOptions.RuntimeLibraryOrder?.ToList();
        try
        {
            WhisperRuntimePin.Pin(Whisper.net.LibraryLoader.RuntimeLibrary.Cpu);

            Assert.Equal(
                new[] { Whisper.net.LibraryLoader.RuntimeLibrary.Cpu },
                Whisper.net.LibraryLoader.RuntimeOptions.RuntimeLibraryOrder);

            WhisperRuntimePin.EnsureLoaded(
                Whisper.net.LibraryLoader.RuntimeLibrary.Cpu,
                Whisper.net.LibraryLoader.RuntimeLibrary.Cpu);

            var mismatch = Assert.Throws<TranscriptionModelLoadException>(() =>
                WhisperRuntimePin.EnsureLoaded(
                    Whisper.net.LibraryLoader.RuntimeLibrary.Cpu,
                    Whisper.net.LibraryLoader.RuntimeLibrary.Cuda12));
            Assert.Contains("no silent fallback", mismatch.Message, StringComparison.OrdinalIgnoreCase);

            var none = Assert.Throws<TranscriptionModelLoadException>(() =>
                WhisperRuntimePin.EnsureLoaded(Whisper.net.LibraryLoader.RuntimeLibrary.Cpu, null));
            Assert.Contains("not proven loaded", none.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (originalOrder is not null)
                Whisper.net.LibraryLoader.RuntimeOptions.RuntimeLibraryOrder = originalOrder;
        }
    }

    [Fact]
    public void Construction_does_not_load_model_lazily()
    {
        using var temp = new TempDirectory();
        var backend = CreateMissing(Path.Combine(temp.Path, "nope.bin"));
        Assert.NotNull(backend);
    }

    [Fact]
    public async Task Options_provider_is_re_evaluated_before_each_load_attempt()
    {
        using var temp = new TempDirectory();
        var firstModel = Path.Combine(temp.Path, "first-missing.bin");
        var secondModel = Path.Combine(temp.Path, "second-missing.bin");
        var vadPath = Path.Combine(temp.Path, "missing-vad.bin");
        var useSecond = false;
        var log = new RecordingLog();
        using var backend = new LocalWhisperBackend(
            () => new LocalWhisperBackendOptions(
                useSecond ? secondModel : firstModel,
                BackendRuntime.Cuda,
                1,
                0.5,
                vadPath),
            log);

        var first = await Assert.ThrowsAsync<TranscriptionModelLoadException>(
            () => backend.PreloadAsync(CancellationToken.None));
        Assert.Contains("first-missing.bin", first.Message, StringComparison.OrdinalIgnoreCase);

        useSecond = true;
        var second = await Assert.ThrowsAsync<TranscriptionModelLoadException>(
            () => backend.PreloadAsync(CancellationToken.None));
        Assert.Contains("second-missing.bin", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(log.Contains("second-missing.bin"));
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
