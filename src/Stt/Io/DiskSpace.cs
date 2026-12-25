namespace Stt.Io;

/// <summary>Single free-disk-space probe for the volume containing a directory.</summary>
public static class DiskSpace
{
    public static long GetFreeBytes(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var fullPath = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
            throw new IOException("Could not determine the volume root for " + directory);
        return new DriveInfo(root).AvailableFreeSpace;
    }
}
