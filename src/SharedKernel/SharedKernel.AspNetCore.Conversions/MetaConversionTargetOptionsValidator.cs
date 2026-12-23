using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Checks the <see cref="MetaConversionTargetOptions"/> of one connection name when the host starts; a failure names the configuration
/// key or the setting, never a configured value.
/// </summary>
/// <param name="connectionName">The connection name, which is also the options name.</param>
internal sealed partial class MetaConversionTargetOptionsValidator(string connectionName) : IValidateOptions<MetaConversionTargetOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, MetaConversionTargetOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(name, connectionName, StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Skip;
        }

        if (MetaConnection.Parse(options.ConnectionString) is null)
        {
            return ValidateOptionsResult.Fail(
                $"Set ConnectionStrings:{connectionName} to {MetaConnection.DatasetIdKey}=<the dataset (pixel) id, 5 to 20 digits>;"
                + $"{MetaConnection.AccessTokenKey}=<an access token of the dataset, without white space>, or leave it out to send no conversions to Meta.");
        }

        if (!VersionPattern().IsMatch(options.GraphApiVersion ?? string.Empty))
        {
            return ValidateOptionsResult.Fail($"{nameof(MetaConversionTargetOptions.GraphApiVersion)} must look like v27.0.");
        }

        return ValidateOptionsResult.Success;
    }

    [GeneratedRegex(@"^v\d{1,3}\.\d{1,2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex VersionPattern();
}
