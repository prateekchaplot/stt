using Stt.Config;
using Stt.Hotkeys;

namespace Stt.Tests;

public sealed class HotkeyBindingTests
{
    private sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
    {
        private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Attempts { get; } = new();
        public List<string> Registered { get; } = new();
        public bool Disposed { get; private set; }
        public event Action? HotkeyPressed;

        public void Fail(string gesture) => _unavailable.Add(gesture);

        public bool TryProbe(HotkeyGesture gesture, out int errorCode)
        {
            var label = gesture.ToString();
            Attempts.Add("probe:" + label);
            if (_unavailable.Contains(label))
            {
                errorCode = 1409; // ERROR_HOTKEY_ALREADY_REGISTERED
                return false;
            }

            errorCode = 0;
            return true;
        }

        public bool TryRegister(HotkeyGesture gesture, out int errorCode)
        {
            var label = gesture.ToString();
            Attempts.Add(label);
            if (_unavailable.Contains(label))
            {
                errorCode = 1409; // ERROR_HOTKEY_ALREADY_REGISTERED
                return false;
            }

            Registered.Add(label);
            errorCode = 0;
            return true;
        }

        public void Unregister()
        {
        }

        public void Press() => HotkeyPressed?.Invoke();

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void Default_configured_hotkey_binds_ctrl_alt_d_first()
    {
        var registrar = new FakeHotkeyRegistrar();
        var log = new RecordingLog();

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Alt+D", log);

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Alt+D", result!.ActiveGesture.ToString());
        Assert.False(result.UsedFallback);
        Assert.Equal(new[] { "Ctrl+Alt+D" }, registrar.Attempts);
        Assert.True(log.Contains("Ctrl+Alt+D"));
    }

    [Fact]
    public void Primary_failure_binds_fallback_ctrl_alt_space()
    {
        var registrar = new FakeHotkeyRegistrar();
        registrar.Fail("Ctrl+Alt+D");
        var log = new RecordingLog();

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Alt+D", log);

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Alt+Space", result!.ActiveGesture.ToString());
        Assert.True(result.UsedFallback);
        Assert.Equal(new[] { "Ctrl+Alt+D", "Ctrl+Alt+Space" }, registrar.Attempts);
        Assert.True(log.Contains("Ctrl+Alt+Space"));
    }

    [Fact]
    public void Neither_combo_binding_fails_with_error_log()
    {
        var registrar = new FakeHotkeyRegistrar();
        registrar.Fail("Ctrl+Alt+D");
        registrar.Fail("Ctrl+Alt+Space");
        var log = new RecordingLog();

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Alt+D", log);

        Assert.Null(result);
        Assert.Equal(new[] { "Ctrl+Alt+D", "Ctrl+Alt+Space" }, registrar.Attempts);
        Assert.True(log.Contains("ERROR"));
        Assert.True(log.Contains("hotkey"));
    }

    [Fact]
    public void Unparseable_configured_hotkey_logs_and_falls_back_to_primary()
    {
        var registrar = new FakeHotkeyRegistrar();
        var log = new RecordingLog();

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Alt+Banana", log);

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Alt+D", result!.ActiveGesture.ToString());
        Assert.Equal(new[] { "Ctrl+Alt+D" }, registrar.Attempts);
        Assert.True(log.Contains("unparseable"));
    }

    [Fact]
    public void Custom_configured_hotkey_binds_before_fallback()
    {
        var registrar = new FakeHotkeyRegistrar();
        var log = new RecordingLog();

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Shift+K", log);

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Shift+K", result!.ActiveGesture.ToString());
        Assert.Equal(new[] { "Ctrl+Shift+K" }, registrar.Attempts);
    }

    [Fact]
    public void Failed_custom_hotkey_falls_back_to_ctrl_alt_space()
    {
        var registrar = new FakeHotkeyRegistrar();
        registrar.Fail("Ctrl+Shift+K");

        var result = HotkeyBinder.Bind(registrar, "Ctrl+Shift+K", new RecordingLog());

        Assert.NotNull(result);
        Assert.Equal("Ctrl+Alt+Space", result!.ActiveGesture.ToString());
        Assert.True(result.UsedFallback);
        Assert.Equal(new[] { "Ctrl+Shift+K", "Ctrl+Alt+Space" }, registrar.Attempts);
    }

    [Fact]
    public void Hotkey_press_event_is_forwarded()
    {
        var registrar = new FakeHotkeyRegistrar();
        registrar.HotkeyPressed += () => registrar.Attempts.Add("pressed");

        registrar.Press();

        Assert.Contains("pressed", registrar.Attempts);
    }

    [Fact]
    public void Win32_mapping_maps_modifiers_with_norepeat_and_keys()
    {
        var ctrlAltD = HotkeyGesture.Parse("Ctrl+Alt+D");
        Assert.Equal(0x0002u | 0x0001u | 0x4000u, HotkeyWin32.ToModifiers(ctrlAltD));
        Assert.Equal(0x44u, HotkeyWin32.ToVirtualKey(ctrlAltD));

        var ctrlAltSpace = HotkeyGesture.Parse("Ctrl+Alt+Space");
        Assert.Equal(0x20u, HotkeyWin32.ToVirtualKey(ctrlAltSpace));

        var shiftWinA = HotkeyGesture.Parse("Shift+Win+A");
        Assert.Equal(0x0004u | 0x0008u | 0x4000u, HotkeyWin32.ToModifiers(shiftWinA));
        Assert.Equal(0x41u, HotkeyWin32.ToVirtualKey(shiftWinA));
    }

    [Fact]
    public void Non_ascii_key_is_rejected_consistently_by_parser_and_win32_mapping()
    {
        Assert.False(HotkeyGesture.TryParse("Ctrl+Alt+é", out _));
        var unicodeKey = new HotkeyGesture(new[] { KeyModifier.Ctrl, KeyModifier.Alt }, "é");
        Assert.Throws<FormatException>(() => HotkeyWin32.ToVirtualKey(unicodeKey));
    }
}
