using System.Drawing;

namespace Stt.Tests;

internal static class IconTestSupport
{
    public static int[] ArgbPixels(Icon icon)
    {
        using var bitmap = icon.ToBitmap();
        return ArgbPixels(bitmap);
    }

    public static int[] ArgbPixels(Bitmap bitmap)
    {
        var pixels = new int[bitmap.Width * bitmap.Height];
        var index = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
                pixels[index++] = bitmap.GetPixel(x, y).ToArgb();
        }

        return pixels;
    }

    public static int[] ExpectedAppIconPixels(int width, int height)
    {
        using var expectedIcon = new Icon(
            RepoPaths.FilePath("src", "Stt", "app.ico"),
            new Size(width, height));
        using var expectedBitmap = expectedIcon.ToBitmap();
        return ArgbPixels(expectedBitmap);
    }
}
