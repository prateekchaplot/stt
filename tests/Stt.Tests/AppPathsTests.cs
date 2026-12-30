using Stt.Tray;

namespace Stt.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void Paths_live_under_local_app_data_murmur_and_not_the_app_folder()
    {
        var localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(localAppData))
            localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths = AppPaths.ForCurrentUser();

        Assert.Equal(Path.Combine(localAppData, "murmur"), paths.DataDirectory);
        Assert.Equal(Path.Combine(localAppData, "murmur", "config.json"), paths.ConfigPath);
        Assert.Equal(Path.Combine(localAppData, "murmur", "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(localAppData, "murmur", "vocabulary.txt"), paths.VocabularyPath);
        Assert.Equal(Path.Combine(localAppData, "murmur", "models"), paths.ModelsDirectory);
        Assert.False(paths.DataDirectory.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Local_app_data_environment_override_isolates_current_user_profile()
    {
        var tempLocalAppData = Path.Combine(Path.GetTempPath(), "stt-isolated-profile");

        var paths = AppPaths.ForCurrentUser(name =>
            name == "LOCALAPPDATA" ? tempLocalAppData : null);

        Assert.Equal(Path.Combine(tempLocalAppData, "murmur"), paths.DataDirectory);
        Assert.Equal(Path.Combine(tempLocalAppData, "murmur", "models"), paths.ModelsDirectory);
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
        var rendered = new Dictionary<string, int[]> { ["Flash"] = IconTestSupport.ArgbPixels(icons.Flash) };
        foreach (var state in Enum.GetValues<TrayState>())
        {
            Assert.NotNull(icons.ForState(state));
            Assert.NotSame(icons.ForState(state), icons.Flash);
            rendered[state.ToString()] = IconTestSupport.ArgbPixels(icons.ForState(state));
        }

        Assert.Equal(4, Enum.GetValues<TrayState>().Length);
        Assert.Equal(5, rendered.Count);
        foreach (var first in rendered)
        {
            foreach (var second in rendered)
            {
                if (first.Key != second.Key)
                    Assert.False(first.Value.SequenceEqual(second.Value), $"{first.Key} and {second.Key} icons must be visually distinct.");
            }
        }
    }

    [Fact]
    public void Tray_idle_icon_is_pixel_identical_to_the_shared_app_icon()
    {
        using var icons = TrayIcons.Create();
        using var appIcon = AppIcon.Load();

        Assert.Equal(IconTestSupport.ArgbPixels(appIcon), IconTestSupport.ArgbPixels(icons.ForState(TrayState.Idle)));
    }
}
