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

    public static AppPaths ForCurrentUser() => ForRoot(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "stt"));
}
