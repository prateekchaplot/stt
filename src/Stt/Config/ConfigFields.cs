namespace Stt.Config;

/// <summary>Shared field names, JSON locations, and validation for editable config keys.</summary>
public static class ConfigFields
{
    public static string Name(ConfigField field) => field switch
    {
        ConfigField.Hotkey => "hotkey",
        ConfigField.Autostart => "autostart",
        ConfigField.SilenceTimeoutSeconds => "silence.timeoutSeconds",
        ConfigField.ModelFile => "model.file",
        _ => field.ToString(),
    };

    public static (string? Section, string Key) Location(ConfigField field) => field switch
    {
        ConfigField.Hotkey => (null, "hotkey"),
        ConfigField.Autostart => (null, "autostart"),
        ConfigField.SilenceTimeoutSeconds => ("silence", "timeoutSeconds"),
        ConfigField.ModelFile => ("model", "file"),
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown config field."),
    };

    public static bool IsValidModelFile(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return false;

        var expanded = PathExpansion.Expand(candidate);
        if (expanded.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return false;

        return Path.IsPathFullyQualified(expanded);
    }
}
