using System.Runtime.InteropServices;

namespace Stt.Autostart;

/// <summary>
/// Reads and writes Windows .lnk files through the built-in WScript.Shell COM object.
/// No third-party dependency; works for the non-elevated per-user Startup folder.
/// </summary>
public sealed class WshShortcutStore : IShortcutStore
{
    public bool Exists(string shortcutPath) => File.Exists(shortcutPath);

    public ShortcutTarget? Read(string shortcutPath)
    {
        if (!File.Exists(shortcutPath))
            return null;

        var (shell, shortcut) = OpenShortcut(shortcutPath);
        try
        {
            var type = shortcut.GetType();
            var targetPath = type.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty;
            var workingDirectory = type.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty;
            return new ShortcutTarget(targetPath, workingDirectory);
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    public void Create(string shortcutPath, ShortcutTarget target)
    {
        var (shell, shortcut) = OpenShortcut(shortcutPath);
        try
        {
            var type = shortcut.GetType();
            type.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { target.TargetPath });
            type.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { target.WorkingDirectory });
            type.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { "Murmur local dictation" });
            type.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    public void Delete(string shortcutPath)
    {
        if (File.Exists(shortcutPath))
            File.Delete(shortcutPath);
    }

    private static (object Shell, object Shortcut) OpenShortcut(string shortcutPath)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(GetShellType())!;
            shortcut = shell.GetType().InvokeMember(
                "CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                binder: null,
                target: shell,
                args: new object[] { shortcutPath })!;
            var opened = (shell, shortcut);
            shell = null;
            shortcut = null;
            return opened;
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    private static Type GetShellType() =>
        Type.GetTypeFromProgID("WScript.Shell")
        ?? throw new InvalidOperationException("WScript.Shell COM object is not available.");

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            try
            {
                Marshal.FinalReleaseComObject(value);
            }
            catch (ArgumentException)
            {
            }
        }
    }
}
