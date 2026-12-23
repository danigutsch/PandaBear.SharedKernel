using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Checks the <see cref="Ga4ConversionTargetOptions"/> of one connection name when the host starts; a failure names the configuration
/// key or the setting, never a configured value.
/// </summary>
/// <param name="connectionName">The connection name, which is also the options name.</param>
internal sealed class Ga4ConversionTargetOptionsValidator(string connectionName) : IValidateOptions<Ga4ConversionTargetOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, Ga4ConversionTargetOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(name, connectionName, StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Skip;
        }

        if (Ga4Connection.Parse(options.ConnectionString) is null)
        {
            return ValidateOptionsResult.Fail(
                $"Set ConnectionStrings:{connectionName} to {Ga4Connection.MeasurementIdKey}=<the measurement id of the web data stream, G- and upper-case letters or digits>;"
                + $"{Ga4Connection.ApiSecretKey}=<an API secret of that stream, letters and digits>, optionally followed by ;{Ga4Connection.RegionKey}={Ga4Connection.EuRegion}"
                + " to collect in the EU, the only region value, or leave it out to send no conversions to Google Analytics.");
        }

        if (options.Endpoint is not { IsAbsoluteUri: true, Scheme: "https", UserInfo.Length: 0, Query.Length: 0, Fragment.Length: 0 })
        {
            return ValidateOptionsResult.Fail($"{nameof(Ga4ConversionTargetOptions.Endpoint)} must be an absolute https address without user info, query or fragment.");
        }

        return ValidateOptionsResult.Success;
    }
}
