using System.Runtime.ExceptionServices;
using Stt.Settings;

namespace Stt.Tests;

/// <summary>
/// Form-construction seam for the real Settings Window. Builds it from the existing fake
/// presenter harnesses on an STA thread so form-level tests exercise the production view wiring.
/// </summary>
internal static class SettingsFormTestSupport
{
    public static SettingsForm CreateForm(
        SettingsTestHarness settings,
        ModelsDiagnosticsTestHarness? models = null,
        Form? owner = null) =>
        new(settings.Presenter, owner, models?.Models);

    public static void WithForm(
        SettingsTestHarness settings,
        ModelsDiagnosticsTestHarness? models,
        Action<SettingsForm> test,
        Form? owner = null)
    {
        RunOnSta(() =>
        {
            using var form = CreateForm(settings, models, owner);
            test(form);
        });
    }

    public static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
