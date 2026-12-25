using SharedKernel.Results;

namespace SharedKernel.Packages.Tool;

/// <summary>The <c>--minimum-release-age-days</c> option: the release age that overrides the configured one.</summary>
internal sealed class MinimumAgeOption : System.CommandLine.Option<int?>
{
    private const string OptionName = "--minimum-release-age-days";

    /// <summary>Creates the option.</summary>
    public MinimumAgeOption()
        : base(OptionName)
    {
        Description = "Days a release must have been public before it is allowed, 0 to 3650. Defaults to minimumReleaseAgeDays in the configuration; one of the two is required.";
        HelpName = "days";
    }

    /// <summary>Resolves the release-age override or the repository setting required to review updates.</summary>
    public static Result<MinimumReleaseAge> Resolve(PackagesConfiguration configuration, int? overrideDays)
    {
        if (overrideDays is { } days)
        {
            return MinimumReleaseAge.FromDays(days, OptionName);
        }

        return configuration.MinimumReleaseAge is { } configured
            ? Result.Ok(configured)
            : Result.Error<MinimumReleaseAge>($"Give {OptionName} or set minimumReleaseAgeDays in {PackagesConfiguration.RelativePath}.");
    }
}
