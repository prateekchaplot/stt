using System.Globalization;

namespace Stt.Formatting;

/// <summary>Shared decimal byte-size display formatting for diagnostics and hardware fit text.</summary>
public static class ByteSizeFormatter
{
    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1_000_000_000L)
            return (bytes / 1_000_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        if (bytes >= 1_000_000L)
            return (bytes / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
        if (bytes >= 1_000L)
            return (bytes / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        return bytes.ToString(CultureInfo.InvariantCulture) + " bytes";
    }

    public static string FormatExactBytes(long bytes) =>
        bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";
}
