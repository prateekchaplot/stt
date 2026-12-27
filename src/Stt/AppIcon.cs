using System.Drawing;

namespace Stt;

/// <summary>
/// Loads the single committed multi-size application icon embedded in this assembly and
/// applies it to user-facing windows. The hidden tray-owner form does not use it.
/// </summary>
internal static class AppIcon
{
    private const string ResourceName = "Stt.app.ico";

    public static Icon Load()
    {
        using var resource = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded application icon '{ResourceName}' is missing.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        // Keep the icon's backing stream alive for as long as the Icon instance exists.
        return new Icon(new MemoryStream(buffer.ToArray(), writable: false), new Size(32, 32));
    }

    public static void Apply(Form form)
    {
        ArgumentNullException.ThrowIfNull(form);
        form.ShowIcon = true;
        form.Icon = Load();
    }
}
