using Stt.Hardware;

namespace Stt.Tests;

public sealed class HardwareDetectorTests
{
    [Fact]
    public void Reports_nvidia_gpu_name_total_vram_free_disk_and_available_runtime()
    {
        var probe = new FakeHardwareProbe
        {
            Gpu = new NvidiaGpuInfo("NVIDIA GeForce RTX 4060 Laptop GPU", 8188),
            MissingRuntimeFiles = Array.Empty<string>(),
            FreeDiskBytes = 120_000_000_000L,
        };

        var report = new HardwareDetector(probe).Detect(@"C:\data\stt\models");

        Assert.Equal(@"C:\data\stt\models", probe.LastDirectory);
        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", report.NvidiaGpuName);
        Assert.Equal(8188, report.TotalVramMb);
        Assert.Equal(120_000_000_000L, report.FreeDiskBytes);
        Assert.Equal(CudaRuntimeStatus.Available, report.RuntimeStatus);
        Assert.Empty(report.MissingRuntimeFiles);
        Assert.Equal(HardwareSupportStatus.Supported, report.SupportStatus);
        Assert.True(report.IsSupported);
        Assert.False(report.IsUnsupported);
        Assert.Equal(string.Empty, report.Guidance);
        Assert.Contains("available", report.RuntimeStatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void No_nvidia_gpu_reports_unsupported_state_with_explicit_guidance()
    {
        var probe = new FakeHardwareProbe
        {
            Gpu = null,
            MissingRuntimeFiles = Array.Empty<string>(),
            FreeDiskBytes = 120_000_000_000L,
        };

        var report = new HardwareDetector(probe).Detect(@"C:\data\stt\models");

        Assert.Null(report.NvidiaGpuName);
        Assert.Null(report.TotalVramMb);
        Assert.Equal(HardwareSupportStatus.UnsupportedNoNvidiaGpu, report.SupportStatus);
        Assert.True(report.IsUnsupported);
        Assert.Contains("NVIDIA GPU", report.Guidance);
        Assert.Contains("driver", report.Guidance, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Missing_cuda_runtime_reports_unsupported_state_with_missing_files_and_guidance()
    {
        var probe = new FakeHardwareProbe
        {
            Gpu = new NvidiaGpuInfo("NVIDIA GeForce RTX 4060 Laptop GPU", 8188),
            MissingRuntimeFiles = new[] { "cudart64_12.dll", "cudnn64_9.dll" },
            FreeDiskBytes = 120_000_000_000L,
        };

        var report = new HardwareDetector(probe).Detect(@"C:\data\stt\models");

        Assert.Equal("NVIDIA GeForce RTX 4060 Laptop GPU", report.NvidiaGpuName);
        Assert.Equal(CudaRuntimeStatus.Missing, report.RuntimeStatus);
        Assert.Equal(new[] { "cudart64_12.dll", "cudnn64_9.dll" }, report.MissingRuntimeFiles);
        Assert.Equal(HardwareSupportStatus.UnsupportedCudaRuntimeMissing, report.SupportStatus);
        Assert.True(report.IsUnsupported);
        Assert.Contains("cudart64_12.dll", report.Guidance);
        Assert.Contains("cudnn64_9.dll", report.Guidance);
        Assert.Contains("driver", report.Guidance, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("runtime", report.RuntimeStatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Detector_clamps_invalid_probe_values_and_keeps_detection_non_throwing()
    {
        var probe = new FakeHardwareProbe
        {
            Gpu = new NvidiaGpuInfo("NVIDIA GeForce RTX 4060 Laptop GPU", 8188),
            MissingRuntimeFiles = Array.Empty<string>(),
            FreeDiskBytes = -5,
        };

        var report = new HardwareDetector(probe).Detect(@"C:\data\stt\models");

        Assert.Equal(0, report.FreeDiskBytes);
        Assert.True(report.IsSupported);
    }

    [Fact]
    public void Windows_probe_checks_required_cuda_runtime_files_in_the_supplied_directory()
    {
        using var temp = new TempDirectory();
        var probe = new WindowsHardwareProbe(temp.Path, _ => string.Empty);

        var missing = probe.FindMissingCudaRuntimeFiles();

        Assert.Equal(CudaRuntimeFiles.Required, missing);
        Assert.Contains("cudart64_12.dll", CudaRuntimeFiles.Required);
        Assert.Contains("cublas64_12.dll", CudaRuntimeFiles.Required);
        Assert.Contains("cublasLt64_12.dll", CudaRuntimeFiles.Required);
        Assert.Contains("cudnn64_9.dll", CudaRuntimeFiles.Required);

        foreach (var file in CudaRuntimeFiles.Required)
            File.WriteAllText(Path.Combine(temp.Path, file), "stub");

        Assert.Empty(probe.FindMissingCudaRuntimeFiles());
    }

    [Fact]
    public void Windows_probe_falls_back_to_PATH_when_runtime_dlls_are_not_app_local()
    {
        using var appDir = new TempDirectory();
        using var pathDir = new TempDirectory();
        var probe = new WindowsHardwareProbe(appDir.Path, name => name == "PATH" ? pathDir.Path : null);

        Assert.Equal(CudaRuntimeFiles.Required, probe.FindMissingCudaRuntimeFiles());

        foreach (var file in CudaRuntimeFiles.Required)
            File.WriteAllText(Path.Combine(pathDir.Path, file), "stub");

        Assert.Empty(probe.FindMissingCudaRuntimeFiles());

        File.Delete(Path.Combine(pathDir.Path, "cudart64_12.dll"));
        Assert.Equal(new[] { "cudart64_12.dll" }, probe.FindMissingCudaRuntimeFiles());

        // App-local runtime DLLs win without requiring PATH.
        File.WriteAllText(Path.Combine(appDir.Path, "cudart64_12.dll"), "stub");
        Assert.Empty(probe.FindMissingCudaRuntimeFiles());
    }

    private sealed class FakeHardwareProbe : IHardwareProbe
    {
        public NvidiaGpuInfo? Gpu { get; set; }
        public IReadOnlyList<string> MissingRuntimeFiles { get; set; } = Array.Empty<string>();
        public long FreeDiskBytes { get; set; }
        public string? LastDirectory { get; private set; }

        public NvidiaGpuInfo? DetectNvidiaGpu() => Gpu;

        public IReadOnlyList<string> FindMissingCudaRuntimeFiles() => MissingRuntimeFiles;

        public long GetFreeDiskBytes(string directory)
        {
            LastDirectory = directory;
            return FreeDiskBytes;
        }
    }
}
