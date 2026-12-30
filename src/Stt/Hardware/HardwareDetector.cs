namespace Stt.Hardware;

public sealed class HardwareDetector
{
    public const string NoNvidiaGpuGuidance =
        "Murmur requires a Windows 11 x64 PC with an NVIDIA GPU and a compatible NVIDIA driver. " +
        "No NVIDIA GPU was detected. Install or update the NVIDIA graphics driver, or use a supported machine. " +
        "Murmur does not install drivers or a system-wide CUDA runtime.";

    private readonly IHardwareProbe _probe;

    public HardwareDetector(IHardwareProbe probe)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
    }

    public static HardwareDetector CreateDefault() => new(new WindowsHardwareProbe());

    public HardwareReport Detect(string modelsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelsDirectory);

        NvidiaGpuInfo? gpu;
        try
        {
            gpu = _probe.DetectNvidiaGpu();
        }
        catch (Exception)
        {
            gpu = null;
        }

        if (gpu is not null && string.IsNullOrWhiteSpace(gpu.Name))
            gpu = null;

        IReadOnlyList<string> missing;
        try
        {
            missing = _probe.FindMissingCudaRuntimeFiles()?.ToArray() ?? CudaRuntimeFiles.Required.ToArray();
        }
        catch (Exception)
        {
            missing = CudaRuntimeFiles.Required.ToArray();
        }

        long freeDiskBytes;
        try
        {
            freeDiskBytes = Math.Max(0, _probe.GetFreeDiskBytes(modelsDirectory));
        }
        catch (Exception)
        {
            freeDiskBytes = 0;
        }

        var runtimeStatus = missing.Count == 0 ? CudaRuntimeStatus.Available : CudaRuntimeStatus.Missing;
        HardwareSupportStatus supportStatus;
        string guidance;

        if (gpu is null)
        {
            supportStatus = HardwareSupportStatus.UnsupportedNoNvidiaGpu;
            guidance = NoNvidiaGpuGuidance;
        }
        else if (runtimeStatus == CudaRuntimeStatus.Missing)
        {
            supportStatus = HardwareSupportStatus.UnsupportedCudaRuntimeMissing;
            guidance =
                $"NVIDIA GPU detected ({gpu.Name}), but the bundled CUDA 12 runtime is incomplete " +
                $"(missing: {string.Join(", ", missing)}). Replace the Murmur app folder with a complete package. " +
                "Only the NVIDIA graphics driver is required; do not install a system-wide CUDA runtime.";
        }
        else
        {
            supportStatus = HardwareSupportStatus.Supported;
            guidance = string.Empty;
        }

        return new HardwareReport(
            NvidiaGpuName: gpu?.Name,
            TotalVramMb: gpu is null ? null : Math.Max(0, gpu.TotalVramMb),
            FreeDiskBytes: freeDiskBytes,
            RuntimeStatus: runtimeStatus,
            MissingRuntimeFiles: missing,
            SupportStatus: supportStatus,
            Guidance: guidance);
    }
}
