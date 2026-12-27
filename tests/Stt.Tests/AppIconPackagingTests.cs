using System.Buffers.Binary;
using System.Xml.Linq;

namespace Stt.Tests;

public sealed class AppIconPackagingTests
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
    public void App_icon_asset_is_committed_with_required_multi_sizes()
    {
        var path = RepoFile("src", "Stt", "app.ico");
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
    public void App_project_embeds_the_committed_icon_via_ApplicationIcon()
    {
        var csprojPath = RepoFile("src", "Stt", "Stt.csproj");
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
            Path.GetFullPath(RepoFile("src", "Stt", "app.ico")),
            resolvedIcon);
    }
}
