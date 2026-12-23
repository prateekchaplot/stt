namespace Stt.Insertion;

/// <summary>
/// Re-verifies immediately before injecting that the captured Focus App still holds foreground focus.
/// </summary>
public interface IFocusVerifier
{
    bool IsFocused(IntPtr windowHandle);
}

public sealed class ForegroundFocusVerifier : IFocusVerifier
{
    private readonly IForegroundWindowProvider _foreground;

    public ForegroundFocusVerifier(IForegroundWindowProvider foreground)
    {
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
    }

    public bool IsFocused(IntPtr windowHandle) =>
        windowHandle != IntPtr.Zero && _foreground.GetForegroundWindow() == windowHandle;
}
