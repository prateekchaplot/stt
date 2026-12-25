using System.Runtime.InteropServices;
using System.Text;
using Stt.Io;

namespace Stt.Hardware;

/// <summary>
/// Runtime DLLs bundled with the app so no system-wide CUDA runtime or PATH setup is required.
/// nvcuda.dll (the NVIDIA display driver) is intentionally not redistributed.
/// </summary>
public static class CudaRuntimeFiles
{
    public static IReadOnlyList<string> Required { get; } = Array.AsReadOnly(new[]
    {
        "cudart64_12.dll",
        "cublas64_12.dll",
        "cublasLt64_12.dll",
        "cudnn64_9.dll",
        "cudnn_adv64_9.dll",
        "cudnn_cnn64_9.dll",
        "cudnn_engines_precompiled64_9.dll",
        "cudnn_engines_runtime_compiled64_9.dll",
        "cudnn_engines_tensor_ir64_9.dll",
        "cudnn_ext64_9.dll",
        "cudnn_graph64_9.dll",
        "cudnn_heuristic64_9.dll",
        "cudnn_ops64_9.dll",
    });
}

/// <summary>Default Windows probe: NVIDIA GPU via the driver's CUDA API, bundled runtime files, free disk.</summary>
public sealed class WindowsHardwareProbe : IHardwareProbe
{
    private readonly string _runtimeDirectory;
    private readonly Func<string, string?> _getEnvironmentVariable;

    public WindowsHardwareProbe(
        string? runtimeDirectory = null,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        _runtimeDirectory = runtimeDirectory ?? AppContext.BaseDirectory;
        _getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
    }

    public NvidiaGpuInfo? DetectNvidiaGpu()
    {
        try
        {
            if (NvCudaNative.cuInit(0) != 0)
                return null;
            if (NvCudaNative.cuDeviceGetCount(out var count) != 0 || count <= 0)
                return null;
            if (NvCudaNative.cuDeviceGet(out var device, 0) != 0)
                return null;

            var name = new StringBuilder(256);
            if (NvCudaNative.cuDeviceGetName(name, name.Capacity, device) != 0)
                return null;
            if (NvCudaNative.cuDeviceTotalMemV2(out var bytes, device) != 0)
                return null;

            var nameText = name.ToString().Trim();
            if (nameText.Length == 0)
                return null;

            var megabytes = (int)Math.Ceiling(bytes / (1024.0 * 1024.0));
            return new NvidiaGpuInfo(nameText, megabytes);
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> FindMissingCudaRuntimeFiles()
    {
        var missing = new List<string>();
        var pathDirectories = ResolvePathDirectories();
        foreach (var fileName in CudaRuntimeFiles.Required)
        {
            if (ExistsInAppDirectory(fileName))
                continue;
            if (pathDirectories.Any(directory => File.Exists(Path.Combine(directory, fileName))))
                continue;
            missing.Add(fileName);
        }

        return missing;
    }

    private bool ExistsInAppDirectory(string fileName) =>
        File.Exists(Path.Combine(_runtimeDirectory, fileName));

    private IReadOnlyList<string> ResolvePathDirectories()
    {
        var path = _getEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
            return Array.Empty<string>();

        var directories = new List<string>();
        foreach (var rawEntry in path.Split(Path.PathSeparator))
        {
            var entry = rawEntry.Trim().Trim('"');
            if (entry.Length > 0)
                directories.Add(entry);
        }

        return directories;
    }

    public long GetFreeDiskBytes(string directory)
    {
        try
        {
            return DiskSpace.GetFreeBytes(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }

    private static class NvCudaNative
    {
        [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int cuInit(uint flags);

        [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int cuDeviceGetCount(out int count);

        [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int cuDeviceGet(out int device, int ordinal);

        [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        internal static extern int cuDeviceGetName(StringBuilder name, int len, int device);

        [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "cuDeviceTotalMem_v2")]
        internal static extern int cuDeviceTotalMemV2(out nuint bytes, int device);
    }
}
