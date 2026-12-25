using Stt.Settings;

namespace Stt.Tests;

public sealed class HotkeyCaptureRulesTests
{
    [Theory]
    [InlineData(true, false, false, false, Keys.K, "Ctrl+K")]
    [InlineData(false, true, true, false, Keys.Space, "Alt+Shift+Space")]
    [InlineData(true, false, false, true, Keys.A, "Ctrl+Win+A")]
    [InlineData(false, false, false, false, Keys.D, "D")]
    [InlineData(true, false, false, false, Keys.F1, "")]
    public void Capture_formats_supported_modifiers_with_letters_or_space(
        bool ctrl,
        bool alt,
        bool shift,
        bool win,
        Keys key,
        string expected)
    {
        Assert.Equal(expected, HotkeyCaptureControl.FormatGesture(ctrl, alt, shift, win, key));
    }

    [Theory]
    [InlineData("Ctrl+Shift+K", true)]
    [InlineData("win+space", true)]
    [InlineData("Ctrl+Alt+Banana", false)]
    [InlineData("D", false)]
    [InlineData("", false)]
    public void Capture_rules_accept_only_supported_gesture_strings(string text, bool expected)
    {
        Assert.Equal(expected, HotkeyCaptureRules.IsValidGestureText(text));
    }
}
