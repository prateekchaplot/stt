using Stt.Formatting;

namespace Stt.Tests;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData(1, 1, 0, 0, "1.1")]
    [InlineData(2, 3, 4, 5, "2.3")]
    [InlineData(1, 0, 0, 0, "1.0")]
    public void Formatter_returns_major_minor_for_runtime_version(
        int major, int minor, int build, int revision, string expected)
    {
        Assert.Equal(expected, AppVersion.Format(new Version(major, minor, build, revision)));
    }

    [Fact]
    public void Formatter_returns_unknown_when_runtime_version_is_absent()
    {
        Assert.Equal("unknown", AppVersion.Format(null));
    }
}
