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
        ModelsDiagnosticsTestHarness? models = null) =>
        new(settings.Presenter, null, models?.Models);

    public static void WithForm(
        SettingsTestHarness settings,
        ModelsDiagnosticsTestHarness? models,
        Action<SettingsForm> test)
    {
        RunOnSta(() =>
        {
            using var form = CreateForm(settings, models);
            test(form);
        });
    }

    public static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    public static TabControl Tabs(SettingsForm form) =>
        Descendants(form).OfType<TabControl>().Single();

    public static TabPage Tab(SettingsForm form, string name) =>
        Tabs(form).TabPages.Cast<TabPage>().Single(page => page.Text == name);

    public static string[] TextsIn(Control root) =>
        new[] { root }
            .Concat(Descendants(root))
            .Select(control => control.Text)
            .Where(text => !string.IsNullOrEmpty(text))
            .ToArray();

    public static string[] VisibleTextsIn(Control root) =>
        new[] { root }
            .Concat(Descendants(root))
            .Where(control => control.Visible)
            .Select(control => control.Text)
            .Where(text => !string.IsNullOrEmpty(text))
            .ToArray();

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

    public static void PumpUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            if (condition())
                return;
            Thread.Sleep(10);
        }

        throw new TimeoutException("Timed out waiting for condition.");
    }

    public static void PumpEvents(int rounds = 5)
    {
        for (var i = 0; i < rounds; i++)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }
}
