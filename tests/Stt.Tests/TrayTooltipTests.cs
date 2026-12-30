using Stt.Tray;

namespace Stt.Tests;

public sealed class TrayTooltipTests
{
    [Fact]
    public void Tooltip_states_active_hotkey_and_tray_state()
    {
        Assert.Equal("Murmur — idle", TrayIconController.FormatTooltip(TrayState.Idle, null));
        Assert.Equal(
            "Murmur — listening (Ctrl+Alt+D)",
            TrayIconController.FormatTooltip(TrayState.Listening, "Ctrl+Alt+D"));
        Assert.Equal(
            "Murmur — transcribing (Ctrl+Alt+Space)",
            TrayIconController.FormatTooltip(TrayState.Transcribing, "Ctrl+Alt+Space"));
        Assert.Equal(
            "Murmur — failed (Ctrl+Shift+K)",
            TrayIconController.FormatTooltip(TrayState.Failed, "Ctrl+Shift+K"));
    }

    [Fact]
    public void Tooltip_is_capped_to_notify_icon_limit()
    {
        var tooltip = TrayIconController.FormatTooltip(TrayState.Transcribing, new string('X', 100));
        Assert.True(tooltip.Length <= 63);
    }
}
