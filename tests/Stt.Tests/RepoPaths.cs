namespace Stt.Tests;

internal static class RepoPaths
{
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "stt.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    public static string FilePath(params string[] parts) =>
        Path.Combine(new[] { Root() }.Concat(parts).ToArray());
}
