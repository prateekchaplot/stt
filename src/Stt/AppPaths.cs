namespace Stt;

public sealed record AppPaths(
    string DataDirectory,
    string ConfigPath,
    string LogsDirectory,
    string VocabularyPath,
    string ModelsDirectory)
{
    public static AppPaths ForRoot(string dataDirectory) => new(
        DataDirectory: dataDirectory,
        ConfigPath: Path.Combine(dataDirectory, "config.json"),
        LogsDirectory: Path.Combine(dataDirectory, "logs"),
        VocabularyPath: Path.Combine(dataDirectory, "vocabulary.txt"),
        ModelsDirectory: Path.Combine(dataDirectory, "models"));

    public static AppPaths ForCurrentUser() => ForCurrentUser(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Resolves the profile under LOCALAPPDATA. Honoring the environment variable lets smoke runs
    /// use an isolated profile without touching the signed-in user's real data directory.
    /// </summary>
    public static AppPaths ForCurrentUser(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        var localAppData = getEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(localAppData))
            localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return ForRoot(Path.Combine(localAppData, "murmur"));
    }

    /// <summary>
    /// Resolves the per-user Startup folder. Honoring APPDATA lets smoke runs isolate autostart
    /// shortcut writes alongside the isolated LOCALAPPDATA profile.
    /// </summary>
    public static string ResolveStartupDirectory(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        var appData = getEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(appData))
            return Path.Combine(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup");
        return Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    }
}
