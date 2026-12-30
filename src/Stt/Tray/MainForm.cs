namespace Stt.Tray;

/// <summary>
/// Hidden main form owning the WinForms message pump and a closeable handle.
/// Visible UI lives in the tray icon and Settings Window.
/// </summary>
public sealed class MainForm : Form
{
    public MainForm()
    {
        Name = "SttMainForm";
        Text = "Murmur";
        ShowInTaskbar = false;
        ShowIcon = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        MinimizeBox = false;
        MaximizeBox = false;
        WindowState = FormWindowState.Minimized;
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!IsHandleCreated)
            CreateHandle();
        base.SetVisibleCore(false);
    }
}
