namespace Stt.Tray;

/// <summary>
/// Hidden main form. The tray icon is the entire v1 UI; the form exists only to own the
/// WinForms message pump and give the app a closeable handle.
/// </summary>
public sealed class MainForm : Form
{
    public MainForm()
    {
        Name = "SttMainForm";
        Text = "stt";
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
