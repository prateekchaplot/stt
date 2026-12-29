namespace Stt.Formatting;

/// <summary>Shared concise app-version formatting for user-visible text, logs, and diagnostics.</summary>
public static class AppVersion
{
    public static string Format(Version? version) =>
        version is null ? "unknown" : $"{version.Major}.{version.Minor}";
}
