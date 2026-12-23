using System.CommandLine;
using System.Globalization;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>An option whose value is a positive integer written as digits only, the same on every machine.</summary>
internal sealed class PositiveIdOption : Option<long>
{
    /// <summary>Creates the option.</summary>
    public PositiveIdOption(string name, string description)
        : base(name)
    {
        Description = description;
        Required = true;
        HelpName = "n";
        CustomParser = result =>
        {
            var text = result.Tokens is [.., var token] ? token.Value : string.Empty;
            if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
            {
                return id;
            }

            result.AddError($"{name} requires a positive integer.");
            return 0;
        };
    }
}
