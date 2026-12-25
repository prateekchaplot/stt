using Stt.Config;
using Stt.Hotkeys;

namespace Stt.Tests;

public sealed class ToggleHotkeyManagerTests
{
    private sealed class FakeRegistrar : IHotkeyRegistrar
    {
        private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _registerFailures = new(StringComparer.OrdinalIgnoreCase);
        private int _probeCalls;

        public List<string> Attempts { get; } = new();
        public string? Registered { get; private set; }
        public int UnregisterCalls { get; private set; }
        public bool Disposed { get; private set; }
        public event Action? HotkeyPressed;

        public void FailProbe(string gesture) => _unavailable.Add(gesture);
        public void FailRegister(string gesture) => _registerFailures.Add(gesture);
        public void Press() => HotkeyPressed?.Invoke();

        public bool TryProbe(HotkeyGesture gesture, out int errorCode)
        {
            var label = gesture.ToString();
            _probeCalls++;
            Attempts.Add("probe:" + label);
            if (_unavailable.Contains(label))
            {
                errorCode = 1409;
                return false;
            }

            errorCode = 0;
            return true;
        }

        public bool TryRegister(HotkeyGesture gesture, out int errorCode)
        {
            var label = gesture.ToString();
            Attempts.Add("register:" + label);
            if (Registered is not null)
            {
                UnregisterCalls++;
                Registered = null;
            }

            if (_registerFailures.Contains(label))
            {
                errorCode = 1409;
                return false;
            }

            Registered = label;
            errorCode = 0;
            return true;
        }

        public void Unregister()
        {
            if (Registered is not null)
            {
                UnregisterCalls++;
                Registered = null;
            }
        }

        public void Dispose() => Disposed = true;
    }

    private static ToggleHotkeyManager Create(FakeRegistrar registrar, RecordingLog? log = null) =>
        new(registrar, log ?? new RecordingLog());

    [Fact]
    public void Initial_bind_records_active_gesture()
    {
        var registrar = new FakeRegistrar();
        var manager = Create(registrar);

        var result = manager.BindInitial("Ctrl+Alt+D");

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Alt+D", manager.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", registrar.Registered);
    }

    [Fact]
    public void Change_probes_then_swaps_active_hotkey_atomically()
    {
        var registrar = new FakeRegistrar();
        var manager = Create(registrar);
        manager.BindInitial("Ctrl+Alt+D");
        registrar.Attempts.Clear();

        var result = manager.TryChange(HotkeyGesture.Parse("Ctrl+Shift+K"), out var error);

        Assert.True(result.Succeeded);
        Assert.Equal(0, error);
        Assert.Equal("Ctrl+Shift+K", manager.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Shift+K", registrar.Registered);
        Assert.Equal(new[] { "probe:Ctrl+Shift+K", "register:Ctrl+Shift+K" }, registrar.Attempts);
    }

    [Fact]
    public void Probe_failure_keeps_previous_binding_and_does_not_save_or_fallback()
    {
        var registrar = new FakeRegistrar();
        registrar.FailProbe("Ctrl+Shift+K");
        var manager = Create(registrar);
        manager.BindInitial("Ctrl+Alt+D");
        registrar.Attempts.Clear();

        var result = manager.TryChange(HotkeyGesture.Parse("Ctrl+Shift+K"), out var error);

        Assert.False(result.Succeeded);
        Assert.Equal(1409, error);
        Assert.Equal("Ctrl+Alt+D", manager.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", registrar.Registered);
        Assert.Equal(new[] { "probe:Ctrl+Shift+K" }, registrar.Attempts);
    }

    [Fact]
    public void Registration_failure_after_probe_restores_previous_binding()
    {
        var registrar = new FakeRegistrar();
        registrar.FailRegister("Ctrl+Shift+K");
        var manager = Create(registrar);
        manager.BindInitial("Ctrl+Alt+D");
        registrar.Attempts.Clear();

        var result = manager.TryChange(HotkeyGesture.Parse("Ctrl+Shift+K"), out var error);

        Assert.False(result.Succeeded);
        Assert.Equal(1409, error);
        Assert.Equal("Ctrl+Alt+D", manager.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", registrar.Registered);
        Assert.Equal(
            new[] { "probe:Ctrl+Shift+K", "register:Ctrl+Shift+K", "register:Ctrl+Alt+D" },
            registrar.Attempts);
    }

    [Fact]
    public void Suspend_unregisters_active_binding_and_rearm_restores_it()
    {
        var registrar = new FakeRegistrar();
        var manager = Create(registrar);
        manager.BindInitial("Ctrl+Alt+D");

        manager.Suspend();

        Assert.True(manager.IsSuspended);
        Assert.Null(registrar.Registered);
        Assert.Equal(1, registrar.UnregisterCalls);

        var rearm = manager.Rearm();

        Assert.True(rearm.Succeeded);
        Assert.False(manager.IsSuspended);
        Assert.Equal("Ctrl+Alt+D", registrar.Registered);
    }

    [Fact]
    public void Hotkey_change_while_suspended_probes_and_defers_registration_until_rearm()
    {
        var registrar = new FakeRegistrar();
        var manager = Create(registrar);
        manager.BindInitial("Ctrl+Alt+D");
        manager.Suspend();
        registrar.Attempts.Clear();

        var change = manager.TryChange(HotkeyGesture.Parse("Ctrl+Shift+K"), out _);

        Assert.True(change.Succeeded);
        Assert.Equal("Ctrl+Shift+K", manager.ActiveGesture!.ToString());
        Assert.True(manager.IsSuspended);
        Assert.Null(registrar.Registered);
        Assert.Equal(new[] { "probe:Ctrl+Shift+K" }, registrar.Attempts);

        var rearm = manager.Rearm();

        Assert.True(rearm.Succeeded);
        Assert.Equal("Ctrl+Shift+K", registrar.Registered);
    }
}
