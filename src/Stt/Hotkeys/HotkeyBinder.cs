using Stt.Config;

namespace Stt.Hotkeys;

public interface IHotkeyRegistrar : IDisposable
{
    event Action? HotkeyPressed;

    bool TryRegister(HotkeyGesture gesture, out int errorCode);

    /// <summary>
    /// Checks whether a combo can be registered without disturbing the active binding.
    /// </summary>
    bool TryProbe(HotkeyGesture gesture, out int errorCode) => TryRegister(gesture, out errorCode);

    /// <summary>Releases the active binding, if any.</summary>
    void Unregister()
    {
    }
}

public sealed record HotkeyBindingResult(HotkeyGesture ActiveGesture, bool UsedFallback)
{
    public string ActiveLabel => ActiveGesture.ToString();
}

/// <summary>
/// Binds the configured Toggle hotkey, then the Ctrl+Alt+Space fallback; the first combo
/// that binds wins. Unparseable configured text falls back to Ctrl+Alt+D with a log line.
/// </summary>
public static class HotkeyBinder
{
    public const string FallbackText = "Ctrl+Alt+Space";

    private static readonly HotkeyGesture PrimaryDefault = HotkeyGesture.Parse(AppConfig.DefaultHotkey);
    private static readonly HotkeyGesture Fallback = HotkeyGesture.Parse(FallbackText);

    public static HotkeyBindingResult? Bind(IHotkeyRegistrar registrar, string? configuredHotkey, Stt.Logging.IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(registrar);
        ArgumentNullException.ThrowIfNull(log);

        HotkeyGesture configured;
        if (HotkeyGesture.TryParse(configuredHotkey, out var parsed) && parsed is not null)
        {
            configured = parsed;
        }
        else
        {
            log.Info($"hotkey: unparseable configured hotkey '{configuredHotkey}'; falling back to {AppConfig.DefaultHotkey}");
            configured = PrimaryDefault;
        }

        var candidates = new List<HotkeyGesture> { configured };
        if (!string.Equals(configured.ToString(), FallbackText, StringComparison.OrdinalIgnoreCase))
            candidates.Add(Fallback);

        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var label = candidate.ToString();
            if (registrar.TryRegister(candidate, out var errorCode))
            {
                var usedFallback = i > 0;
                log.Info($"hotkey: registered {label}" + (usedFallback ? " (fallback)" : string.Empty));
                return new HotkeyBindingResult(candidate, usedFallback);
            }

            log.Info($"hotkey: failed to register {label}; win32Error={errorCode}");
        }

        log.Error("hotkey: no hotkey combo could be registered");
        return null;
    }
}
