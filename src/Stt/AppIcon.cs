using System.Drawing;

namespace Stt;

/// <summary>
/// Loads the single committed multi-size application icon embedded in this assembly and
/// applies it to user-facing windows. The hidden tray-owner form does not use it.
/// </summary>
internal static class AppIcon
{
    private const string ResourceName = "Stt.app.ico";
    private static readonly byte[] IconData = ReadIconData();

    private static byte[] ReadIconData()
    {
        using var resource = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded application icon '{ResourceName}' is missing.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static Icon Load()
    {
        using var stream = new MemoryStream(IconData, writable: false);
        return new Icon(stream, new Size(32, 32));
    }

    public static void Apply(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        var icon = Load();
        form.ShowIcon = true;
        form.Icon = icon;
        form.Disposed += (_, _) => icon.Dispose();
    }
}
