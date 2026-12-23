using System.Text.RegularExpressions;

namespace Stt.Config;

public static partial class PathExpansion
{
    public static string Expand(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.Contains('%'))
            return value;

        return TokenRegex().Replace(value, match =>
        {
            var name = match.Groups[1].Value;
            var replacement = Environment.GetEnvironmentVariable(name);
            return replacement ?? match.Value;
        });
    }

    [GeneratedRegex("%([^%]+)%")]
    private static partial Regex TokenRegex();
}
