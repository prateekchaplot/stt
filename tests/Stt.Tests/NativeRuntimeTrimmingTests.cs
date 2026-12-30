namespace Stt.Tests;

public sealed class NativeRuntimeTrimmingTests
{
    private static readonly string[] PreservedRuntimeDirectories =
    [
        Path.Combine("win-x64"),
        Path.Combine("cuda12", "win-x64"),
        Path.Combine("vulkan", "win-x64"),
    ];

    private static readonly string[] ExcludedRuntimeDirectories =
    [
        Path.Combine("vulkan", "linux-x64"),
        Path.Combine("win-arm64"),
        Path.Combine("win-x86"),
    ];

    [Fact]
    public void Build_output_preserves_only_win_x64_native_runtime_binaries()
    {
        var runtimesDir = Path.Combine(AppContext.BaseDirectory, "runtimes");
        Assert.True(Directory.Exists(runtimesDir), $"missing runtimes directory: {runtimesDir}");

        foreach (var relative in PreservedRuntimeDirectories)
        {
            var whisperDll = Path.Combine(runtimesDir, relative, "whisper.dll");
            Assert.True(File.Exists(whisperDll), $"missing preserved runtime binary: {whisperDll}");
        }

        foreach (var relative in ExcludedRuntimeDirectories)
        {
            var excludedDir = Path.Combine(runtimesDir, relative);
            Assert.False(Directory.Exists(excludedDir), $"unexpected non-win-x64 runtime directory: {excludedDir}");
        }
    }
}
