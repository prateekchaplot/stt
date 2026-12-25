using System.Runtime.InteropServices;
using Stt.Config;

namespace Stt.Settings;

/// <summary>
/// Key-capture control for the Toggle hotkey: captures one or more of Ctrl/Alt/Shift/Win plus
/// A-Z or Space and raises the raw gesture text for presenter validation/probing.
/// </summary>
public sealed class HotkeyCaptureControl : TextBox
{
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    public HotkeyCaptureControl()
    {
        ReadOnly = true;
        ShortcutsEnabled = false;
        Cursor = Cursors.Hand;
        BackColor = SystemColors.Window;
        TextAlign = HorizontalAlignment.Left;
    }

    public event Action<string>? GestureCaptured;

    public static string FormatGesture(bool ctrl, bool alt, bool shift, bool win, Keys key)
    {
        var keyName = key switch
        {
            Keys.Space => "Space",
            >= Keys.A and <= Keys.Z => ((char)('A' + (key - Keys.A))).ToString(),
            _ => null,
        };

        if (keyName is null)
            return string.Empty;

        var parts = new List<string>(5);
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        if (win) parts.Add("Win");
        parts.Add(keyName);
        return string.Join("+", parts);
    }

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var modifiers = ModifierKeys;
        var ctrl = (modifiers & Keys.Control) == Keys.Control;
        var alt = (modifiers & Keys.Alt) == Keys.Alt;
        var shift = (modifiers & Keys.Shift) == Keys.Shift;
        var win = IsKeyDown(VkLWin) || IsKeyDown(VkRWin);
        var gesture = FormatGesture(ctrl, alt, shift, win, e.KeyCode);
        if (gesture.Length == 0)
        {
            base.OnKeyDown(e);
            return;
        }

        e.SuppressKeyPress = true;
        e.Handled = true;
        GestureCaptured?.Invoke(gesture);
    }

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    private static bool IsKeyDown(int virtualKey) => (GetKeyState(virtualKey) & 0x8000) != 0;
}

/// <summary>Static checks for hotkey capture output; actual parsing stays in HotkeyGesture.</summary>
public static class HotkeyCaptureRules
{
    public static bool IsValidGestureText(string? text) =>
        HotkeyGesture.TryParse(text, out var gesture) && gesture is not null;
}
