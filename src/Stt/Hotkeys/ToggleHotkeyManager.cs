using Stt.Config;
using Stt.Logging;

namespace Stt.Hotkeys;

public sealed record HotkeySwapResult(bool Succeeded, HotkeyGesture? ActiveGesture, int ErrorCode = 0);

public sealed record HotkeyRearmResult(bool Succeeded, int ErrorCode = 0);

/// <summary>
/// Owns the live Toggle hotkey: probes new combos before swapping, restores the previous binding
/// when registration fails, and suspends/re-arms while the Settings Window is open.
/// </summary>
public sealed class ToggleHotkeyManager
{
    private readonly IHotkeyRegistrar _registrar;
    private readonly IAppLog _log;
    private readonly object _gate = new();
    private HotkeyGesture? _active;
    private bool _suspended;
    private bool _bound;

    public ToggleHotkeyManager(IHotkeyRegistrar registrar, IAppLog log)
    {
        _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public HotkeyGesture? ActiveGesture
    {
        get
        {
            lock (_gate)
                return _active;
        }
    }

    public bool IsSuspended
    {
        get
        {
            lock (_gate)
                return _suspended;
        }
    }

    /// <summary>Startup binding: configured combo, then Ctrl+Alt+Space fallback.</summary>
    public HotkeyBindingResult? BindInitial(string? configuredHotkey)
    {
        lock (_gate)
        {
            var result = HotkeyBinder.Bind(_registrar, configuredHotkey, _log);
            if (result is null)
                return null;

            _active = result.ActiveGesture;
            _bound = true;
            _suspended = false;
            return result;
        }
    }

    public HotkeySwapResult TryChange(HotkeyGesture gesture, out int errorCode)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        lock (_gate)
        {
            if (_active is not null && GesturesEqual(_active, gesture) && !_suspended)
            {
                errorCode = 0;
                return new HotkeySwapResult(true, _active);
            }

            if (!_registrar.TryProbe(gesture, out var probeError))
            {
                errorCode = probeError;
                _log.Info($"hotkey: probe failed for {gesture}; win32Error={probeError}");
                return new HotkeySwapResult(false, _active, probeError);
            }

            if (_suspended)
            {
                _active = gesture;
                _log.Info($"hotkey: active hotkey updated while suspended to {gesture}");
                errorCode = 0;
                return new HotkeySwapResult(true, _active);
            }

            var previous = _active;
            if (_registrar.TryRegister(gesture, out var registerError))
            {
                _active = gesture;
                _bound = true;
                errorCode = 0;
                _log.Info($"hotkey: changed active hotkey to {gesture}");
                return new HotkeySwapResult(true, _active);
            }

            errorCode = registerError;
            _log.Info($"hotkey: failed to register {gesture}; win32Error={registerError}; restoring {previous}");
            if (previous is not null)
            {
                if (_registrar.TryRegister(previous, out var restoreError))
                {
                    _active = previous;
                    _bound = true;
                }
                else
                {
                    _active = previous;
                    _bound = false;
                    _log.Error($"hotkey: failed to restore {previous}; win32Error={restoreError}");
                }
            }
            else
            {
                _active = null;
                _bound = false;
            }

            return new HotkeySwapResult(false, _active, registerError);
        }
    }

    /// <summary>Rolls the active gesture back to a previously-known binding.</summary>
    public HotkeySwapResult Restore(HotkeyGesture? gesture)
    {
        lock (_gate)
        {
            if (gesture is null)
            {
                if (_bound)
                {
                    _registrar.Unregister();
                    _bound = false;
                }

                _active = null;
                return new HotkeySwapResult(true, null);
            }

            if (_suspended)
            {
                _active = gesture;
                return new HotkeySwapResult(true, _active);
            }

            if (_bound && _active is not null && GesturesEqual(_active, gesture))
                return new HotkeySwapResult(true, _active);

            if (_registrar.TryRegister(gesture, out var errorCode))
            {
                _active = gesture;
                _bound = true;
                _log.Info($"hotkey: restored active hotkey to {gesture}");
                return new HotkeySwapResult(true, _active);
            }

            _active = gesture;
            _bound = false;
            _log.Error($"hotkey: failed to restore active hotkey to {gesture}; win32Error={errorCode}");
            return new HotkeySwapResult(false, _active, errorCode);
        }
    }

    public void Suspend()
    {
        lock (_gate)
        {
            if (_suspended)
                return;

            _suspended = true;
            if (_bound)
            {
                _registrar.Unregister();
                _bound = false;
            }

            _log.Info($"hotkey: suspended; active={_active}");
        }
    }

    public HotkeyRearmResult Rearm()
    {
        lock (_gate)
        {
            if (!_suspended)
                return new HotkeyRearmResult(true);

            if (_active is null)
            {
                _suspended = false;
                return new HotkeyRearmResult(true);
            }

            if (_registrar.TryRegister(_active, out var errorCode))
            {
                _suspended = false;
                _bound = true;
                _log.Info($"hotkey: re-armed {_active}");
                return new HotkeyRearmResult(true);
            }

            _log.Error($"hotkey: failed to re-arm {_active}; win32Error={errorCode}");
            return new HotkeyRearmResult(false, errorCode);
        }
    }

    private static bool GesturesEqual(HotkeyGesture left, HotkeyGesture right) =>
        string.Equals(left.ToString(), right.ToString(), StringComparison.OrdinalIgnoreCase);
}
