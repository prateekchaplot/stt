namespace Stt.Hardware;

public enum CudaRuntimeStatus
{
    Available,
    Missing,
}

public enum HardwareSupportStatus
{
    Supported,
    UnsupportedNoNvidiaGpu,
    UnsupportedCudaRuntimeMissing,
}

public sealed record NvidiaGpuInfo(string Name, int TotalVramMb);

/// <summary>Testable seam for hardware and runtime detection.</summary>
public interface IHardwareProbe
{
    NvidiaGpuInfo? DetectNvidiaGpu();

    IReadOnlyList<string> FindMissingCudaRuntimeFiles();

    long GetFreeDiskBytes(string directory);
}

/// <summary>Detected machine facts (the Hardware Report) used to rank Transcription Models.</summary>
public sealed record HardwareReport(
    string? NvidiaGpuName,
    int? TotalVramMb,
    long FreeDiskBytes,
    CudaRuntimeStatus RuntimeStatus,
    IReadOnlyList<string> MissingRuntimeFiles,
    HardwareSupportStatus SupportStatus,
    string Guidance)
{
    public bool IsSupported => SupportStatus == HardwareSupportStatus.Supported;

    public bool IsUnsupported => !IsSupported;

    public string RuntimeStatusText => RuntimeStatus == CudaRuntimeStatus.Available
        ? "CUDA 12 runtime available"
        : "CUDA 12 runtime missing files: " + string.Join(", ", MissingRuntimeFiles);
}
