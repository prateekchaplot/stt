using Stt.Logging;

namespace Stt.Autostart;

public sealed record ShortcutTarget(string TargetPath, string WorkingDirectory);

public interface IShortcutStore
{
    bool Exists(string shortcutPath);

    ShortcutTarget? Read(string shortcutPath);

    void Create(string shortcutPath, ShortcutTarget target);

    void Delete(string shortcutPath);
}

public enum AutostartAction
{
    Created,
    Updated,
    UpToDate,
    Removed,
    AlreadyAbsent,
    Failed,
}

public sealed record AutostartSyncResult(AutostartAction Action, string ShortcutPath, Exception? Error = null);

public interface IAutostartSync
{
    AutostartSyncResult Sync(bool enabled, string exePath);
}

public sealed class AutostartManager : IAutostartSync
{
    public const string ShortcutFileName = "murmur.lnk";

    private readonly IShortcutStore _store;
    private readonly string _startupFolder;
    private readonly IAppLog _log;

    public string ShortcutPath { get; }

    public AutostartManager(IShortcutStore store, string startupFolder, IAppLog log)
    {
        _store = store;
        _startupFolder = startupFolder;
        _log = log;
        ShortcutPath = Path.Combine(startupFolder, ShortcutFileName);
    }

    public AutostartSyncResult Sync(bool enabled, string exePath)
    {
        try
        {
            if (!enabled)
            {
                if (_store.Exists(ShortcutPath))
                {
                    _store.Delete(ShortcutPath);
                    _log.Info("autostart: shortcut removed (autostart disabled)");
                    return new AutostartSyncResult(AutostartAction.Removed, ShortcutPath);
                }

                _log.Info("autostart: disabled; no shortcut present");
                return new AutostartSyncResult(AutostartAction.AlreadyAbsent, ShortcutPath);
            }

            var expectedWorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty;
            var exists = _store.Exists(ShortcutPath);
            if (exists)
            {
                var current = _store.Read(ShortcutPath);
                if (current is not null &&
                    PathsEqual(current.TargetPath, exePath) &&
                    PathsEqual(current.WorkingDirectory, expectedWorkingDirectory))
                {
                    _log.Info("autostart: shortcut up to date");
                    return new AutostartSyncResult(AutostartAction.UpToDate, ShortcutPath);
                }
            }

            Directory.CreateDirectory(_startupFolder);
            _store.Create(ShortcutPath, new ShortcutTarget(exePath, expectedWorkingDirectory));
            if (exists)
            {
                _log.Info("autostart: refreshed stale shortcut");
                return new AutostartSyncResult(AutostartAction.Updated, ShortcutPath);
            }

            _log.Info("autostart: shortcut created");
            return new AutostartSyncResult(AutostartAction.Created, ShortcutPath);
        }
        catch (Exception ex)
        {
            _log.Error("autostart: failed to sync shortcut", ex);
            return new AutostartSyncResult(AutostartAction.Failed, ShortcutPath, ex);
        }
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            return false;

        return string.Equals(left.Trim().TrimEnd('\\'), right.Trim().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
