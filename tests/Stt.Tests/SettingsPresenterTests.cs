using System.Text.Json;
using Stt.Config;
using Stt.Sessions;
using Stt.Settings;

namespace Stt.Tests;

public sealed class SettingsPresenterTests
{
    [Fact]
    public void Presenter_initializes_general_and_vocabulary_state()
    {
        using var h = new SettingsTestHarness(
            configJson: SettingsTestHarness.CustomConfigJson,
            vocabularyText: "# comment\nKubernetes\ngRPC\n");

        var p = h.Presenter;

        Assert.Equal("Ctrl+Shift+K", p.HotkeyText);
        Assert.False(p.Autostart);
        Assert.Equal(12.5, p.SilenceTimeoutSeconds);
        Assert.Equal("12.5 s", p.SilenceTimeoutDisplay);
        Assert.Equal("# comment\nKubernetes\ngRPC\n", p.VocabularyText);
        Assert.Equal(2, p.VocabularyTermCount);
        Assert.False(p.VocabularyExceedsWarning);
        Assert.Null(p.VocabularyWarning);
        Assert.Null(p.HotkeyError);
        Assert.Null(p.AutostartError);
        Assert.Null(p.SilenceTimeoutError);
        Assert.Null(p.VocabularyError);
        Assert.False(p.IsDownloadInProgress);
    }

    [Fact]
    public void Hotkey_capture_probes_saves_normalizes_and_clears_error()
    {
        using var h = new SettingsTestHarness();

        var result = h.Presenter.SetHotkey("ctrl+shift+space");

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.True(h.Presenter.SetHotkey("ctrl+shift+space") is not null);
        Assert.Equal("Ctrl+Shift+Space", h.Presenter.HotkeyText);
        Assert.Null(h.Presenter.HotkeyError);
        Assert.False(h.Presenter.CanRetryHotkey);
        Assert.Equal("Ctrl+Shift+Space", h.ReadConfigFile().Hotkey.ToString());
        Assert.Contains("probe:Ctrl+Shift+Space", h.Registrar.Attempts);
    }

    [Fact]
    public void Hotkey_unavailable_keeps_previous_hotkey_and_shows_inline_error_without_fallback()
    {
        using var h = new SettingsTestHarness();
        h.Registrar.FailProbe("Ctrl+Shift+K");
        var before = h.ReadConfigText();

        var result = h.Presenter.SetHotkey("Ctrl+Shift+K");

        Assert.Equal(SettingsApplyStatus.RegistrationFailed, result.Status);
        Assert.Equal("Ctrl+Alt+D", h.Presenter.HotkeyText);
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));
        Assert.False(h.Presenter.CanRetryHotkey);
        Assert.Equal(before, h.ReadConfigText());
        Assert.Equal("Ctrl+Alt+D", h.Hotkeys.ActiveGesture!.ToString());
        Assert.DoesNotContain(h.Registrar.Attempts, attempt => attempt.StartsWith("register:"));
    }

    [Fact]
    public void Hotkey_invalid_combo_is_rejected_without_probing_and_keeps_previous()
    {
        using var h = new SettingsTestHarness();

        var result = h.Presenter.SetHotkey("Ctrl+Alt+Banana");

        Assert.Equal(SettingsApplyStatus.InvalidValue, result.Status);
        Assert.Equal("Ctrl+Alt+D", h.Presenter.HotkeyText);
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));
        Assert.False(h.Presenter.CanRetryHotkey);
        Assert.Empty(h.Registrar.Attempts);
    }

    [Fact]
    public void Hotkey_write_failure_reverts_display_offers_retry_and_retry_saves()
    {
        using var h = new SettingsTestHarness();

        Stt.Settings.HotkeyChangeResult failed;
        using (var lockStream = new FileStream(h.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = h.Presenter.SetHotkey("Ctrl+Shift+K");
            Assert.Equal(SettingsApplyStatus.ConfigWriteFailed, failed.Status);
            Assert.Equal("Ctrl+Alt+D", h.Presenter.HotkeyText);
            Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));
            Assert.True(h.Presenter.CanRetryHotkey);
        }

        var retried = h.Presenter.RetryHotkey();

        Assert.NotNull(retried);
        Assert.Equal(SettingsApplyStatus.Applied, retried!.Status);
        Assert.Equal("Ctrl+Shift+K", h.Presenter.HotkeyText);
        Assert.Null(h.Presenter.HotkeyError);
        Assert.False(h.Presenter.CanRetryHotkey);
        Assert.Equal("Ctrl+Shift+K", h.ReadConfigFile().Hotkey.ToString());
    }

    [Fact]
    public void Autostart_sync_failure_rolls_back_checkbox_and_offers_retry()
    {
        using var h = new SettingsTestHarness();
        h.Autostart.OnSync = _ => new Stt.Autostart.AutostartSyncResult(
            Stt.Autostart.AutostartAction.Failed,
            Path.Combine("Startup", "murmur.lnk"),
            new IOException("denied"));

        var failed = h.Presenter.SetAutostart(false);

        Assert.Equal(SettingsApplyStatus.ShortcutSyncFailed, failed.Status);
        Assert.True(h.Presenter.Autostart);
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.AutostartError));
        Assert.False(h.Presenter.CanRetryAutostart);
        Assert.True(h.ReadConfigFile().Autostart);

        h.Autostart.OnSync = null;
        var retried = h.Presenter.SetAutostart(false);

        Assert.Equal(SettingsApplyStatus.Applied, retried.Status);
        Assert.False(h.Presenter.Autostart);
        Assert.Null(h.Presenter.AutostartError);
        Assert.False(h.ReadConfigFile().Autostart);
    }

    [Fact]
    public void Autostart_write_failure_rolls_back_and_retry_succeeds()
    {
        using var h = new SettingsTestHarness();

        using (var lockStream = new FileStream(h.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failed = h.Presenter.SetAutostart(false);
            Assert.Equal(SettingsApplyStatus.ConfigWriteFailed, failed.Status);
            Assert.True(h.Presenter.Autostart);
            Assert.True(h.Presenter.CanRetryAutostart);
            Assert.True(h.ReadConfigFile().Autostart);
        }

        var retried = h.Presenter.RetryAutostart();

        Assert.NotNull(retried);
        Assert.Equal(SettingsApplyStatus.Applied, retried!.Status);
        Assert.False(h.Presenter.Autostart);
        Assert.False(h.Presenter.CanRetryAutostart);
        Assert.Null(h.Presenter.AutostartError);
        Assert.False(h.ReadConfigFile().Autostart);
    }

    [Fact]
    public void Silence_timeout_validates_range_and_step_then_applies_live_and_labels_zero_off()
    {
        using var h = new SettingsTestHarness();

        foreach (var invalid in new[] { -0.5, 0.25, 3600.5, 3601, double.NaN, double.PositiveInfinity })
        {
            var rejected = h.Presenter.SetSilenceTimeoutSeconds(invalid);
            Assert.Equal(SettingsApplyStatus.InvalidValue, rejected.Status);
            Assert.Equal(3, h.Presenter.SilenceTimeoutSeconds);
            Assert.False(string.IsNullOrWhiteSpace(h.Presenter.SilenceTimeoutError));
            Assert.False(h.Presenter.CanRetrySilenceTimeout);
        }

        Assert.DoesNotContain(h.Session.SilenceUpdates, value => value != 3);

        var applied = h.Presenter.SetSilenceTimeoutSeconds(0.5);

        Assert.Equal(SettingsApplyStatus.Applied, applied.Status);
        Assert.Equal(0.5, h.Presenter.SilenceTimeoutSeconds);
        Assert.Equal("0.5 s", h.Presenter.SilenceTimeoutDisplay);
        Assert.Null(h.Presenter.SilenceTimeoutError);
        Assert.Equal(0.5, h.ReadConfigFile().Silence.TimeoutSeconds);
        Assert.Equal(0.5, h.Session.SilenceUpdates[^1]);

        var off = h.Presenter.SetSilenceTimeoutSeconds(0);

        Assert.Equal(SettingsApplyStatus.Applied, off.Status);
        Assert.Equal(0, h.Presenter.SilenceTimeoutSeconds);
        Assert.Equal("Off", h.Presenter.SilenceTimeoutDisplay);
        Assert.Equal(0, h.ReadConfigFile().Silence.TimeoutSeconds);
        Assert.Equal(0, h.Session.SilenceUpdates[^1]);

        var max = h.Presenter.SetSilenceTimeoutSeconds(3600);

        Assert.Equal(SettingsApplyStatus.Applied, max.Status);
        Assert.Equal("3600 s", h.Presenter.SilenceTimeoutDisplay);
    }

    [Fact]
    public void Silence_timeout_write_failure_reverts_and_retry_applies_live()
    {
        using var h = new SettingsTestHarness();

        using (var lockStream = new FileStream(h.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failed = h.Presenter.SetSilenceTimeoutSeconds(1.5);
            Assert.Equal(SettingsApplyStatus.ConfigWriteFailed, failed.Status);
            Assert.Equal(3, h.Presenter.SilenceTimeoutSeconds);
            Assert.True(h.Presenter.CanRetrySilenceTimeout);
            Assert.Equal(3, h.Session.SilenceUpdates[^1]);
        }

        var retried = h.Presenter.RetrySilenceTimeout();

        Assert.NotNull(retried);
        Assert.Equal(SettingsApplyStatus.Applied, retried!.Status);
        Assert.Equal(1.5, h.Presenter.SilenceTimeoutSeconds);
        Assert.Equal(1.5, h.Session.SilenceUpdates[^1]);
        Assert.Null(h.Presenter.SilenceTimeoutError);
    }

    [Fact]
    public void Reset_requires_confirmation_and_resets_only_general_settings()
    {
        using var h = new SettingsTestHarness(
            configJson: SettingsTestHarness.CustomConfigJson,
            vocabularyText: "# keep\nKubernetes\n");
        h.ConfirmResult = false;

        var cancelled = h.Presenter.ResetGeneral();

        Assert.False(cancelled);
        Assert.NotEmpty(h.ConfirmMessages);
        Assert.Equal("Ctrl+Shift+K", h.Presenter.HotkeyText);
        Assert.False(h.Presenter.Autostart);
        Assert.Equal(12.5, h.Presenter.SilenceTimeoutSeconds);
        Assert.Equal(SettingsTestHarness.CustomConfigJson, h.ReadConfigText());

        h.ConfirmResult = true;
        var reset = h.Presenter.ResetGeneral();

        Assert.True(reset);
        Assert.Equal(AppConfig.DefaultHotkey, h.Presenter.HotkeyText);
        Assert.Equal(AppConfig.DefaultAutostart, h.Presenter.Autostart);
        Assert.Equal(AppConfig.DefaultSilenceTimeoutSeconds, h.Presenter.SilenceTimeoutSeconds);
        var final = h.ReadConfigFile();
        Assert.Equal(AppConfig.DefaultHotkey, final.Hotkey.ToString());
        Assert.Equal(AppConfig.DefaultAutostart, final.Autostart);
        Assert.Equal(AppConfig.DefaultSilenceTimeoutSeconds, final.Silence.TimeoutSeconds);
        Assert.Equal("C:\\models\\custom.bin", final.Model.File);
        Assert.Equal(4, final.BeamSize);
        Assert.Equal(0.02, final.Silence.RmsThreshold);
        Assert.Equal(0.6, final.Vad.Threshold);
        Assert.Equal("# keep\nKubernetes\n", h.Presenter.VocabularyText);
        Assert.Equal("# keep\nKubernetes\n", File.ReadAllText(h.VocabPath));
        Assert.False(h.Saver.HasPendingSave);

        using var document = JsonDocument.Parse(h.ReadConfigText());
        Assert.Equal("keep", document.RootElement.GetProperty("unknownKey").GetString());
        Assert.Equal("keep", document.RootElement.GetProperty("model").GetProperty("extra").GetString());
    }

    [Fact]
    public void Reset_hotkey_failure_keeps_previous_hotkey_with_inline_error_and_still_resets_other_general_fields()
    {
        using var h = new SettingsTestHarness(configJson: SettingsTestHarness.CustomConfigJson);
        h.Registrar.FailProbe(AppConfig.DefaultHotkey);

        var reset = h.Presenter.ResetGeneral();

        Assert.False(reset);
        Assert.Equal("Ctrl+Shift+K", h.Presenter.HotkeyText);
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));
        Assert.Equal(AppConfig.DefaultAutostart, h.Presenter.Autostart);
        Assert.Equal(AppConfig.DefaultSilenceTimeoutSeconds, h.Presenter.SilenceTimeoutSeconds);
        var final = h.ReadConfigFile();
        Assert.Equal("Ctrl+Shift+K", final.Hotkey.ToString());
        Assert.Equal(AppConfig.DefaultAutostart, final.Autostart);
        Assert.Equal(AppConfig.DefaultSilenceTimeoutSeconds, final.Silence.TimeoutSeconds);
    }

    [Fact]
    public void External_same_key_conflict_prompts_and_reload_overwrite_cancel_are_honored()
    {
        using var h = new SettingsTestHarness();

        // Reload adopts the external file value.
        File.WriteAllText(h.ConfigPath, h.ReadConfigText().Replace("\"Ctrl+Alt+D\"", "\"Ctrl+Alt+E\""));
        h.ConflictDecision = ConfigConflictDecision.Reload;
        var reloaded = h.Presenter.SetHotkey("Ctrl+Shift+K");
        Assert.Equal(SettingsApplyStatus.ConfigReloaded, reloaded.Status);
        Assert.Single(h.Conflicts);
        Assert.Equal(ConfigField.Hotkey, h.Conflicts[0].Field);
        Assert.Equal("Ctrl+Alt+E", h.Presenter.HotkeyText);
        Assert.Equal("Ctrl+Alt+E", h.ReadConfigFile().Hotkey.ToString());
        Assert.False(h.Presenter.CanRetryHotkey);
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));

        // Overwrite replaces the external same-key value.
        File.WriteAllText(h.ConfigPath, h.ReadConfigText().Replace("\"Ctrl+Alt+E\"", "\"Ctrl+Alt+F\""));
        h.ConflictDecision = ConfigConflictDecision.Overwrite;
        var overwritten = h.Presenter.SetHotkey("Ctrl+Shift+M");
        Assert.Equal(SettingsApplyStatus.Applied, overwritten.Status);
        Assert.Equal(2, h.Conflicts.Count);
        Assert.Equal("Ctrl+Shift+M", h.Presenter.HotkeyText);
        Assert.Equal("Ctrl+Shift+M", h.ReadConfigFile().Hotkey.ToString());
        Assert.Null(h.Presenter.HotkeyError);

        // Cancel leaves the external file untouched and reverts the displayed value.
        File.WriteAllText(h.ConfigPath, h.ReadConfigText().Replace("\"Ctrl+Shift+M\"", "\"Ctrl+Alt+G\""));
        h.ConflictDecision = ConfigConflictDecision.Cancel;
        var cancelled = h.Presenter.SetHotkey("Ctrl+Shift+J");
        Assert.Equal(SettingsApplyStatus.ConfigCancelled, cancelled.Status);
        Assert.Equal(3, h.Conflicts.Count);
        Assert.Equal("Ctrl+Shift+M", h.Presenter.HotkeyText);
        Assert.Equal("Ctrl+Alt+G", h.ReadConfigFile().Hotkey.ToString());
        Assert.False(string.IsNullOrWhiteSpace(h.Presenter.HotkeyError));
        Assert.False(h.Presenter.CanRetryHotkey);
    }

    [Fact]
    public void Vocabulary_update_preserves_raw_content_shows_stats_warns_over_limit_and_debounces_live()
    {
        using var h = new SettingsTestHarness(vocabularyText: "# keep\n");
        Assert.True(h.Service.TryOpenSettings().Opened);
        const string edited = "# keep\n\nAlpha\n# middle\nBeta\n";

        h.Presenter.UpdateVocabularyText(edited);

        Assert.Equal(edited, h.Presenter.VocabularyText);
        Assert.Equal(2, h.Presenter.VocabularyTermCount);
        Assert.Equal(edited.Length, h.Presenter.VocabularyCharacterCount);
        Assert.False(h.Presenter.VocabularyExceedsWarning);
        Assert.Null(h.Presenter.VocabularyWarning);
        Assert.True(h.Saver.HasPendingSave);
        Assert.Equal(TimeSpan.FromMilliseconds(500), h.Scheduler.PendingDelay);
        Assert.Equal("Alpha, Beta.", h.Session.VocabularyUpdates[^1]);
        Assert.Equal("# keep\n", File.ReadAllText(h.VocabPath));

        h.Scheduler.Fire();

        Assert.Equal(edited, File.ReadAllText(h.VocabPath));
        Assert.False(h.Saver.HasPendingSave);
        Assert.Null(h.Presenter.VocabularyError);
        Assert.False(h.Presenter.CanRetryVocabulary);

        var longContent = string.Join("\n", Enumerable.Range(0, 120).Select(i => $"SecretTerm{i:000}")) + "\n";
        Assert.True(longContent.Length > 1500);

        h.Presenter.UpdateVocabularyText(longContent);

        Assert.Equal(120, h.Presenter.VocabularyTermCount);
        Assert.True(h.Presenter.VocabularyExceedsWarning);
        Assert.Contains("1,500", h.Presenter.VocabularyWarning);
    }

    [Fact]
    public void Vocabulary_write_failure_shows_inline_error_and_retry_saves_pending_content()
    {
        using var h = new SettingsTestHarness(vocabularyText: "# keep\nKubernetes\n");
        Assert.True(h.Service.TryOpenSettings().Opened);
        h.Presenter.UpdateVocabularyText("# retry\nTerm One\n");

        using (var lockStream = new FileStream(h.VocabPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            h.Scheduler.Fire();
            Assert.NotNull(h.Presenter.VocabularyError);
            Assert.True(h.Presenter.CanRetryVocabulary);
            Assert.True(h.Presenter.HasUnwrittenVocabulary);
            Assert.Equal("# keep\nKubernetes\n", File.ReadAllText(h.VocabPath));
        }

        var retried = h.Presenter.RetryVocabulary();

        Assert.NotNull(retried);
        Assert.True(retried!.Saved);
        Assert.Null(h.Presenter.VocabularyError);
        Assert.False(h.Presenter.CanRetryVocabulary);
        Assert.False(h.Presenter.HasUnwrittenVocabulary);
        Assert.Equal("# retry\nTerm One\n", File.ReadAllText(h.VocabPath));
    }

    [Fact]
    public void Closing_with_pending_vocabulary_warns_and_confirmed_close_flushes_vocabulary()
    {
        using var h = new SettingsTestHarness(vocabularyText: "# keep\nKubernetes\n");
        Assert.True(h.Service.TryOpenSettings().Opened);
        h.Presenter.UpdateVocabularyText("# changed\nTerm One\n");

        h.ConfirmResult = false;
        Assert.False(h.Presenter.TryClose());
        Assert.Contains(h.ConfirmMessages, message => message.Contains("Vocabulary"));
        Assert.True(h.Presenter.HasUnwrittenVocabulary);
        Assert.Equal("# keep\nKubernetes\n", File.ReadAllText(h.VocabPath));

        h.ConfirmMessages.Clear();
        h.ConfirmResult = true;
        Assert.True(h.Presenter.TryClose());
        Assert.Contains(h.ConfirmMessages, message => message.Contains("Vocabulary"));
        Assert.False(h.Presenter.HasUnwrittenVocabulary);
        Assert.Equal("# changed\nTerm One\n", File.ReadAllText(h.VocabPath));
        Assert.Null(h.Presenter.VocabularyError);
    }

    [Fact]
    public void Closing_without_pending_vocabulary_needs_no_confirmation()
    {
        using var h = new SettingsTestHarness(vocabularyText: "Kubernetes\n");
        h.ConfirmResult = false;

        Assert.True(h.Presenter.TryClose());
        Assert.Empty(h.ConfirmMessages);
    }

    [Fact]
    public void Closing_with_failed_vocabulary_save_warns_again_and_can_stay_open_for_retry()
    {
        using var h = new SettingsTestHarness(vocabularyText: "# keep\nKubernetes\n");
        Assert.True(h.Service.TryOpenSettings().Opened);
        h.Presenter.UpdateVocabularyText("# changed\nTerm One\n");
        var responses = new Queue<bool>(new[] { true, false });
        h.Presenter.Confirm = message =>
        {
            h.ConfirmMessages.Add(message);
            return responses.Dequeue();
        };

        using (var lockStream = new FileStream(h.VocabPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(h.Presenter.TryClose());
            Assert.Equal(2, h.ConfirmMessages.Count);
            Assert.Contains("not been saved", h.ConfirmMessages[0]);
            Assert.Contains("could not be saved", h.ConfirmMessages[1]);
            Assert.True(h.Presenter.HasUnwrittenVocabulary);
            Assert.False(string.IsNullOrWhiteSpace(h.Presenter.VocabularyError));
            Assert.True(h.Presenter.CanRetryVocabulary);
            Assert.Equal("# keep\nKubernetes\n", File.ReadAllText(h.VocabPath));
        }

        h.Presenter.Confirm = _ => true;
        var retried = h.Presenter.RetryVocabulary();
        Assert.NotNull(retried);
        Assert.True(retried!.Saved);
        Assert.Equal("# changed\nTerm One\n", File.ReadAllText(h.VocabPath));
        Assert.True(h.Presenter.TryClose());
    }

    [Fact]
    public void Closing_during_model_download_confirms_and_cancels_download()
    {
        using var h = new SettingsTestHarness();
        h.DownloadGuard.IsDownloadActive = true;

        h.ConfirmResult = false;
        Assert.False(h.Presenter.TryClose());
        Assert.True(h.Presenter.IsDownloadInProgress);
        Assert.Equal(0, h.DownloadGuard.CancelCalls);
        Assert.Contains(h.ConfirmMessages, message => message.Contains("download", StringComparison.OrdinalIgnoreCase));

        h.ConfirmMessages.Clear();
        h.ConfirmResult = true;
        Assert.True(h.Presenter.TryClose());
        Assert.Equal(1, h.DownloadGuard.CancelCalls);
        Assert.Equal(1, h.DownloadGuard.WaitCalls);
        Assert.False(h.Presenter.IsDownloadInProgress);
        Assert.Contains(h.ConfirmMessages, message => message.Contains("Cancel the download"));
    }

    [Fact]
    public void External_conflict_prompt_is_also_wired_for_silence_timeout_and_autostart()
    {
        using var silenceHarness = new SettingsTestHarness();
        File.WriteAllText(
            silenceHarness.ConfigPath,
            silenceHarness.ReadConfigText().Replace("\"timeoutSeconds\": 3", "\"timeoutSeconds\": 5"));
        silenceHarness.ConflictDecision = ConfigConflictDecision.Reload;

        var silence = silenceHarness.Presenter.SetSilenceTimeoutSeconds(1);

        Assert.Equal(SettingsApplyStatus.ConfigReloaded, silence.Status);
        var silenceConflict = Assert.Single(silenceHarness.Conflicts);
        Assert.Equal(ConfigField.SilenceTimeoutSeconds, silenceConflict.Field);
        Assert.Equal(5, silenceHarness.Presenter.SilenceTimeoutSeconds);
        Assert.Equal("5 s", silenceHarness.Presenter.SilenceTimeoutDisplay);
        Assert.False(string.IsNullOrWhiteSpace(silenceHarness.Presenter.SilenceTimeoutError));
        Assert.False(silenceHarness.Presenter.CanRetrySilenceTimeout);

        using var autostartHarness = new SettingsTestHarness();
        File.WriteAllText(
            autostartHarness.ConfigPath,
            autostartHarness.ReadConfigText().Replace("\"autostart\": true", "\"autostart\": false"));
        autostartHarness.ConflictDecision = ConfigConflictDecision.Reload;

        var autostart = autostartHarness.Presenter.SetAutostart(true);

        Assert.Equal(SettingsApplyStatus.ConfigReloaded, autostart.Status);
        var autostartConflict = Assert.Single(autostartHarness.Conflicts);
        Assert.Equal(ConfigField.Autostart, autostartConflict.Field);
        Assert.False(autostartHarness.Presenter.Autostart);
        Assert.False(string.IsNullOrWhiteSpace(autostartHarness.Presenter.AutostartError));
        Assert.False(autostartHarness.Presenter.CanRetryAutostart);
    }

    [Fact]
    public void Presenter_exposes_setup_message_for_unsupported_hardware()
    {
        var state = new SetupState(false, false, true, "no NVIDIA GPU detected");
        using var h = new SettingsTestHarness(setupState: state);

        Assert.True(h.Presenter.SetupState.IsBlocked);
        Assert.Equal("no NVIDIA GPU detected", h.Presenter.SetupMessage);
    }
}
