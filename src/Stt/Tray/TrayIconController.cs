namespace Stt.Tray;

public sealed class TrayIconController : IDisposable
{
    private const int MaxTooltipLength = 63;
    private const int FlashIntervalMs = 140;
    private const int FlashTickCount = 6;

    private readonly TrayIconSet _icons;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly System.Windows.Forms.Timer _flashTimer;
    private TrayState _state = TrayState.Idle;
    private string? _hotkey;
    private bool _flashing;
    private bool _flashIconVisible;
    private int _flashTicks;
    private bool _disposed;

    public event EventHandler? ExitRequested;

    public event EventHandler? SettingsRequested;

    public TrayState State => _state;

    public TrayIconController()
    {
        _icons = TrayIcons.Create();

        _contextMenu = new ContextMenuStrip();
        var settingsItem = new ToolStripMenuItem("Settings…");
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        _contextMenu.Items.Add(settingsItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _contextMenu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            ContextMenuStrip = _contextMenu,
            Visible = false,
        };
        _notifyIcon.DoubleClick += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);

        _flashTimer = new System.Windows.Forms.Timer { Interval = FlashIntervalMs };
        _flashTimer.Tick += OnFlashTick;
        ApplyIconAndTooltip();
    }

    public void Show()
    {
        ThrowIfDisposed();
        _notifyIcon.Visible = true;
    }

    public void SetState(TrayState state)
    {
        ThrowIfDisposed();
        _state = state;
        ApplyIfNotFlashing();
    }

    public void SetHotkey(string? hotkey)
    {
        ThrowIfDisposed();
        _hotkey = hotkey;
        ApplyIfNotFlashing();
    }

    public static string FormatTooltip(TrayState state, string? hotkey)
    {
        var stateLabel = state.ToString().ToLowerInvariant();
        var text = $"Murmur — {stateLabel}";
        if (!string.IsNullOrWhiteSpace(hotkey))
            text += $" ({hotkey})";
        return TruncateTooltip(text);
    }

    public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Warning)
    {
        ThrowIfDisposed();
        _notifyIcon.ShowBalloonTip(5000, title, message, icon);
    }

    /// <summary>
    /// Briefly flashes the tray icon as acknowledgement of a second launch. Not an error.
    /// </summary>
    public void Flash()
    {
        ThrowIfDisposed();
        _flashTicks = 0;
        _flashing = true;
        _flashIconVisible = true;
        _notifyIcon.Icon = _icons.Flash;
        _flashTimer.Stop();
        _flashTimer.Start();
    }

    private void OnFlashTick(object? sender, EventArgs e)
    {
        _flashTicks++;
        if (_flashTicks >= FlashTickCount)
        {
            _flashTimer.Stop();
            _flashing = false;
            _flashIconVisible = false;
            ApplyIconAndTooltip();
            return;
        }

        _flashIconVisible = !_flashIconVisible;
        _notifyIcon.Icon = _flashIconVisible ? _icons.Flash : _icons.ForState(_state);
    }

    private void ApplyIfNotFlashing()
    {
        if (!_flashing)
            ApplyIconAndTooltip();
    }

    private void ApplyIconAndTooltip()
    {
        _notifyIcon.Icon = _icons.ForState(_state);
        _notifyIcon.Text = FormatTooltip(_state, _hotkey);
    }

    private static string TruncateTooltip(string text) =>
        text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TrayIconController));
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _flashTimer.Stop();
        _flashTimer.Tick -= OnFlashTick;
        _flashTimer.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip = null;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _icons.Dispose();
    }
}
