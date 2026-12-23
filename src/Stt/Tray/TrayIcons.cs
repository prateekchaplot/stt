using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Stt.Tray;

public enum TrayState
{
    Idle,
    Listening,
    Transcribing,
    Failed,
}

public sealed class TrayIconSet : IDisposable
{
    private readonly Dictionary<TrayState, Icon> _icons;
    private bool _disposed;

    internal TrayIconSet(Dictionary<TrayState, Icon> icons, Icon flashIcon)
    {
        _icons = icons;
        Flash = flashIcon;
    }

    public Icon Flash { get; }

    public Icon ForState(TrayState state) => _icons[state];

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var icon in _icons.Values)
            icon.Dispose();
        Flash.Dispose();
    }
}

public static class TrayIcons
{
    public static TrayIconSet Create() => new(
        new Dictionary<TrayState, Icon>
        {
            [TrayState.Idle] = DrawIcon(Color.FromArgb(0x4C, 0x56, 0x6A), DrawIdleGlyph),
            [TrayState.Listening] = DrawIcon(Color.FromArgb(0xD9, 0x30, 0x25), DrawListeningGlyph),
            [TrayState.Transcribing] = DrawIcon(Color.FromArgb(0x1A, 0x73, 0xE8), DrawTranscribingGlyph),
            [TrayState.Failed] = DrawIcon(Color.FromArgb(0x8B, 0x00, 0x00), DrawFailedGlyph),
        },
        DrawIcon(Color.FromArgb(0x00, 0xB4, 0xD8), DrawFlashGlyph));

    private delegate void GlyphPainter(Graphics graphics);

    private static Icon DrawIcon(Color background, GlyphPainter painter)
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var backgroundBrush = new SolidBrush(background);
            graphics.FillEllipse(backgroundBrush, 1, 1, 30, 30);
            using var borderPen = new Pen(Color.FromArgb(60, 0, 0, 0), 1.5f);
            graphics.DrawEllipse(borderPen, 1, 1, 30, 30);
            painter(graphics);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var wrapper = Icon.FromHandle(handle);
            return (Icon)wrapper.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void DrawIdleGlyph(Graphics g)
    {
        using var pen = new Pen(Color.White, 3.5f);
        g.DrawEllipse(pen, 10, 10, 12, 12);
    }

    private static void DrawListeningGlyph(Graphics g)
    {
        using var brush = new SolidBrush(Color.White);
        g.FillEllipse(brush, 11, 11, 10, 10);
    }

    private static void DrawTranscribingGlyph(Graphics g)
    {
        using var brush = new SolidBrush(Color.White);
        g.FillEllipse(brush, 7.5f, 14, 4, 4);
        g.FillEllipse(brush, 14f, 14, 4, 4);
        g.FillEllipse(brush, 20.5f, 14, 4, 4);
    }

    private static void DrawFailedGlyph(Graphics g)
    {
        using var pen = new Pen(Color.White, 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, 10, 10, 22, 22);
        g.DrawLine(pen, 22, 10, 10, 22);
    }

    private static void DrawFlashGlyph(Graphics g)
    {
        using var pen = new Pen(Color.White, 3f);
        g.DrawEllipse(pen, 8, 8, 16, 16);
        using var brush = new SolidBrush(Color.White);
        g.FillEllipse(brush, 13, 13, 6, 6);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);
}
