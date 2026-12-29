using System.Buffers.Binary;
using System.Drawing;
using System.Xml.Linq;

namespace Stt.Tests;

public sealed class AppIconPackagingTests
{
    [Fact]
    public void App_icon_asset_is_committed_with_required_multi_sizes()
    {
        var path = RepoPaths.FilePath("src", "Stt", "app.ico");
        Assert.True(File.Exists(path), $"missing app icon asset: {path}");

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 6, "app icon file is too short to be an ICO.");

        var reserved = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0, 2));
        var type = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2, 2));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4, 2));
        Assert.Equal(0, reserved);
        Assert.Equal(1, type);
        Assert.Equal(5, count);

        var sizes = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var entryOffset = 6 + i * 16;
            Assert.True(entryOffset + 16 <= bytes.Length, "ICO directory entry is truncated.");
            var width = bytes[entryOffset] == 0 ? 256 : bytes[entryOffset];
            var height = bytes[entryOffset + 1] == 0 ? 256 : bytes[entryOffset + 1];
            Assert.Equal(width, height);
            var imageBytes = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entryOffset + 8, 4));
            var imageOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entryOffset + 12, 4));
            Assert.True(imageBytes > 0, $"icon frame {width} has no data.");
            Assert.True(imageOffset + imageBytes <= bytes.Length, $"icon frame {width} points outside the file.");
            sizes.Add(width);
        }

        Assert.Equal(new[] { 16, 24, 32, 48, 256 }, sizes.OrderBy(size => size).ToArray());
    }

    [Fact]
    public void App_icon_frames_render_the_tray_idle_design()
    {
        var path = RepoPaths.FilePath("src", "Stt", "app.ico");
        foreach (var size in new[] { 16, 24, 32, 48 })
        {
            using var icon = new Icon(path, new Size(size, size));
            using var bitmap = icon.ToBitmap();
            AssertIdleDesign(bitmap, size);
        }

        var bytes = File.ReadAllBytes(path);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4, 2));
        var largeFrameFound = false;
        for (var i = 0; i < count; i++)
        {
            var entryOffset = 6 + i * 16;
            var width = bytes[entryOffset] == 0 ? 256 : bytes[entryOffset];
            if (width != 256)
                continue;

            largeFrameFound = true;
            var imageBytes = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entryOffset + 8, 4));
            var imageOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entryOffset + 12, 4));
            using var stream = new MemoryStream(bytes, imageOffset, imageBytes, writable: false);
            using var bitmap = new Bitmap(stream);
            AssertIdleDesign(bitmap, 256);
        }

        Assert.True(largeFrameFound, "app.ico must contain a 256px frame.");
    }

    private static void AssertIdleDesign(Bitmap bitmap, int expectedSize)
    {
        Assert.Equal(expectedSize, bitmap.Width);
        Assert.Equal(expectedSize, bitmap.Height);

        var pixels = new List<Color>(expectedSize * expectedSize);
        for (var y = 0; y < expectedSize; y++)
        {
            for (var x = 0; x < expectedSize; x++)
                pixels.Add(bitmap.GetPixel(x, y));
        }

        Assert.Equal(0, pixels[0].A);
        Assert.Contains(pixels, pixel => pixel.A == 255 && pixel.R == 0x4C && pixel.G == 0x56 && pixel.B == 0x6A);
        Assert.Contains(pixels, pixel => pixel.A == 255 && pixel.R == 255 && pixel.G == 255 && pixel.B == 255);
    }

    [Fact]
    public void App_project_embeds_the_committed_icon_via_ApplicationIcon()
    {
        var csprojPath = RepoPaths.FilePath("src", "Stt", "Stt.csproj");
        Assert.True(File.Exists(csprojPath), $"missing app project: {csprojPath}");

        var applicationIcon = XDocument.Load(csprojPath)
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "ApplicationIcon")
            ?.Value
            .Trim();
        Assert.False(string.IsNullOrWhiteSpace(applicationIcon), "Stt.csproj has no ApplicationIcon property.");

        var projectDirectory = Path.GetDirectoryName(csprojPath)!;
        var resolvedIcon = Path.GetFullPath(Path.Combine(projectDirectory, applicationIcon!));
        Assert.Equal(
            Path.GetFullPath(RepoPaths.FilePath("src", "Stt", "app.ico")),
            resolvedIcon);
    }
}
