using System.CommandLine;
using System.Globalization;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>--max-age</c> option: a positive whole number of seconds, minutes or hours, such as <c>90s</c>, <c>40m</c> or <c>1h</c>.</summary>
internal sealed class MaxAgeOption : Option<TimeSpan?>
{
    private const int MaxCount = 1_000_000;

    /// <summary>Creates the option.</summary>
    public MaxAgeOption()
        : base("--max-age")
    {
        Description = "With --token-file: the age from which the token file shows a missed refresh, as a whole number with the unit s, m or h, such as 40m.";
        HelpName = "duration";
        CustomParser = static result =>
        {
            var text = result.Tokens is [.., var token] ? token.Value : string.Empty;
            var seconds = text is [.., var unit] ? unit switch { 's' => 1, 'm' => 60, 'h' => 3600, _ => 0 } : 0;
            if (seconds > 0 && int.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is > 0 and <= MaxCount)
            {
                return TimeSpan.FromSeconds((long)count * seconds);
            }

            result.AddError("--max-age requires a positive whole number with the unit s, m or h, such as 90s, 40m or 1h.");
            return null;
        };
    }
}
