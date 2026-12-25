using Stt.Tray;

namespace Stt.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void Paths_live_under_local_app_data_stt_and_not_the_app_folder()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths = AppPaths.ForCurrentUser();

        Assert.Equal(Path.Combine(localAppData, "stt"), paths.DataDirectory);
        Assert.Equal(Path.Combine(localAppData, "stt", "config.json"), paths.ConfigPath);
        Assert.Equal(Path.Combine(localAppData, "stt", "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(localAppData, "stt", "vocabulary.txt"), paths.VocabularyPath);
        Assert.Equal(Path.Combine(localAppData, "stt", "models"), paths.ModelsDirectory);
        Assert.False(paths.DataDirectory.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Local_app_data_environment_override_isolates_current_user_profile()
    {
        var tempLocalAppData = Path.Combine(Path.GetTempPath(), "stt-isolated-profile");

        var paths = AppPaths.ForCurrentUser(name =>
            name == "LOCALAPPDATA" ? tempLocalAppData : null);

        Assert.Equal(Path.Combine(tempLocalAppData, "stt"), paths.DataDirectory);
        Assert.Equal(Path.Combine(tempLocalAppData, "stt", "models"), paths.ModelsDirectory);
    }

    [Fact]
    public void Startup_directory_honors_app_data_override_for_isolated_profile()
    {
        var tempAppData = Path.Combine(Path.GetTempPath(), "stt-isolated-appdata");

        var startup = AppPaths.ResolveStartupDirectory(name =>
            name == "APPDATA" ? tempAppData : null);

        Assert.Equal(
            Path.Combine(tempAppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup"),
            startup);
    }

    [Fact]
    public void Tray_icon_set_provides_distinct_icons_for_all_four_states_and_flash()
    {
        using var icons = TrayIcons.Create();

        Assert.NotNull(icons.Flash);
        foreach (var state in Enum.GetValues<TrayState>())
        {
            Assert.NotNull(icons.ForState(state));
            Assert.NotSame(icons.ForState(state), icons.Flash);
        }

        Assert.Equal(4, Enum.GetValues<TrayState>().Length);
    }
}
