using System.Drawing;

namespace Stt.Tests;

public sealed class SettingsFormTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "stt.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string RepoFile(params string[] parts) =>
        Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray());

    [Fact]
    public void Settings_window_shows_the_app_icon_not_the_framework_default()
    {
        using var settings = new SettingsTestHarness();
        using var models = new ModelsDiagnosticsTestHarness();
        SettingsFormTestSupport.WithForm(settings, models, form =>
        {
            Assert.True(form.ShowIcon);
            Assert.NotNull(form.Icon);

            using var actualBitmap = form.Icon!.ToBitmap();
            using var expectedIcon = new Icon(
                RepoFile("src", "Stt", "app.ico"),
                new Size(form.Icon.Width, form.Icon.Height));
            using var expectedBitmap = expectedIcon.ToBitmap();
            Assert.Equal(PixelBytes(expectedBitmap), PixelBytes(actualBitmap));
            var pixels = PixelBytes(actualBitmap);
            Assert.Contains(Color.FromArgb(0x1A, 0x73, 0xE8).ToArgb(), pixels);
            Assert.Contains(Color.White.ToArgb(), pixels);

            using var defaultForm = new Form();
            if (defaultForm.Icon is { } defaultIcon)
            {
                using var defaultBitmap = defaultIcon.ToBitmap();
                Assert.NotEqual(PixelBytes(defaultBitmap), PixelBytes(actualBitmap));
            }
        });
    }

    private static int[] PixelBytes(Bitmap bitmap)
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
}
