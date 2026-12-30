using Stt.Autostart;

namespace Stt.Tests;

public sealed class AutostartTests
{
    private const string ExePath = @"C:\Users\prate\apps\stt\Stt.exe";
    private const string ExeDir = @"C:\Users\prate\apps\stt";

    private sealed class FakeShortcutStore : IShortcutStore
    {
        public Dictionary<string, ShortcutTarget> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int CreateCount { get; private set; }
        public int DeleteCount { get; private set; }
        public bool ThrowOnCreate { get; set; }

        public bool Exists(string shortcutPath) => Entries.ContainsKey(shortcutPath);

        public ShortcutTarget? Read(string shortcutPath) => Entries.TryGetValue(shortcutPath, out var value) ? value : null;

        public void Create(string shortcutPath, ShortcutTarget target)
        {
            if (ThrowOnCreate)
                throw new IOException("disk full");
            CreateCount++;
            Entries[shortcutPath] = target;
        }

        public void Delete(string shortcutPath)
        {
            DeleteCount++;
            Entries.Remove(shortcutPath);
        }
    }

    [Fact]
    public void Autostart_true_creates_shortcut_when_missing()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);

        var result = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.Created, result.Action);
        Assert.Equal(Path.Combine(temp.Path, "murmur.lnk"), manager.ShortcutPath);
        Assert.True(store.Exists(manager.ShortcutPath));
        Assert.Equal(ExePath, store.Read(manager.ShortcutPath)!.TargetPath);
        Assert.Equal(ExeDir, store.Read(manager.ShortcutPath)!.WorkingDirectory);
        Assert.True(log.Contains("autostart"));
    }

    [Fact]
    public void Autostart_true_is_noop_when_shortcut_already_points_at_current_exe()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);

        manager.Sync(enabled: true, ExePath);
        var result = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.UpToDate, result.Action);
        Assert.Equal(1, store.CreateCount);
    }

    [Fact]
    public void Deleted_shortcut_self_heals_on_next_launch()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);
        manager.Sync(enabled: true, ExePath);

        store.Delete(manager.ShortcutPath);
        var result = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.Created, result.Action);
        Assert.True(store.Exists(manager.ShortcutPath));
    }

    [Fact]
    public void Stale_shortcut_target_or_working_directory_is_refreshed()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);
        store.Entries[manager.ShortcutPath] = new ShortcutTarget(@"C:\old\folder\Stt.exe", @"C:\old\folder");

        var stale = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.Updated, stale.Action);
        Assert.Equal(ExePath, store.Read(manager.ShortcutPath)!.TargetPath);
        Assert.Equal(ExeDir, store.Read(manager.ShortcutPath)!.WorkingDirectory);

        store.Entries[manager.ShortcutPath] = new ShortcutTarget(ExePath, @"C:\wrong\dir");
        var badWorkingDir = manager.Sync(enabled: true, ExePath);
        Assert.Equal(AutostartAction.Updated, badWorkingDir.Action);
        Assert.Equal(ExeDir, store.Read(manager.ShortcutPath)!.WorkingDirectory);
    }

    [Fact]
    public void Target_comparison_is_case_insensitive()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);
        store.Entries[manager.ShortcutPath] = new ShortcutTarget(ExePath.ToUpperInvariant(), ExeDir.ToUpperInvariant());

        var result = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.UpToDate, result.Action);
    }

    [Fact]
    public void Autostart_false_removes_existing_shortcut_and_is_noop_when_absent()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore();
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);
        manager.Sync(enabled: true, ExePath);

        var removed = manager.Sync(enabled: false, ExePath);
        var absent = manager.Sync(enabled: false, ExePath);

        Assert.Equal(AutostartAction.Removed, removed.Action);
        Assert.Equal(AutostartAction.AlreadyAbsent, absent.Action);
        Assert.False(store.Exists(manager.ShortcutPath));
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public void Store_failure_is_logged_and_does_not_throw()
    {
        using var temp = new TempDirectory();
        var store = new FakeShortcutStore { ThrowOnCreate = true };
        var log = new RecordingLog();
        var manager = new AutostartManager(store, temp.Path, log);

        var result = manager.Sync(enabled: true, ExePath);

        Assert.Equal(AutostartAction.Failed, result.Action);
        Assert.NotNull(result.Error);
        Assert.True(log.Contains("ERROR"));
    }

    [Fact]
    public void Wsh_shortcut_store_creates_reads_and_deletes_a_real_shortcut_in_temp_directory()
    {
        using var temp = new TempDirectory();
        var shortcutPath = Path.Combine(temp.Path, "murmur.lnk");
        var store = new WshShortcutStore();

        Assert.False(store.Exists(shortcutPath));
        Assert.Null(store.Read(shortcutPath));

        var target = new ShortcutTarget(ExePath, ExeDir);
        store.Create(shortcutPath, target);

        Assert.True(store.Exists(shortcutPath));
        var read = store.Read(shortcutPath);
        Assert.NotNull(read);
        Assert.Equal(ExePath, read!.TargetPath, ignoreCase: true);
        Assert.Equal(ExeDir, read.WorkingDirectory.TrimEnd('\\'), ignoreCase: true);

        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath })!;
        try
        {
            var description = shortcut.GetType().InvokeMember("Description", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
            Assert.Equal("Murmur local dictation", description);
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }

        store.Delete(shortcutPath);
        Assert.False(store.Exists(shortcutPath));
        store.Delete(shortcutPath);
    }

    [Fact]
    public void Wsh_shortcut_store_backs_manager_end_to_end_in_temp_startup_folder()
    {
        using var temp = new TempDirectory();
        var startup = Path.Combine(temp.Path, "Startup");
        var log = new RecordingLog();
        var manager = new AutostartManager(new WshShortcutStore(), startup, log);

        var created = manager.Sync(enabled: true, ExePath);
        Assert.Equal(AutostartAction.Created, created.Action);
        Assert.True(File.Exists(manager.ShortcutPath));

        var upToDate = manager.Sync(enabled: true, ExePath);
        Assert.Equal(AutostartAction.UpToDate, upToDate.Action);

        var removed = manager.Sync(enabled: false, ExePath);
        Assert.Equal(AutostartAction.Removed, removed.Action);
        Assert.False(File.Exists(manager.ShortcutPath));
    }
}
