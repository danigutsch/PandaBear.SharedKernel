using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore;

/// <summary>
/// Refuses <see cref="HostFilteringOptions"/> that accept every host, unless configuration acknowledges it with
/// <see cref="ExplicitAllowedHostsExtensions.AllowAnyHostKey"/>.
/// </summary>
/// <param name="configuration">The application configuration.</param>
internal sealed class ExplicitAllowedHostsValidator(IConfiguration configuration) : IValidateOptions<HostFilteringOptions>
{
    /// <summary>The entries the host filter treats as "every host", whatever else the list contains.</summary>
    private static readonly string[] AnyHostEntries = ["*", "0.0.0.0", "[::]"];

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, HostFilteringOptions options)
    {
        var acknowledgement = configuration[ExplicitAllowedHostsExtensions.AllowAnyHostKey];
        if (!string.IsNullOrWhiteSpace(acknowledgement))
        {
            if (!bool.TryParse(acknowledgement, out var allowAnyHost))
            {
                return ValidateOptionsResult.Fail($"{ExplicitAllowedHostsExtensions.AllowAnyHostKey} must be true or false.");
            }

            if (allowAnyHost)
            {
                return ValidateOptionsResult.Success;
            }
        }

        return options.AllowedHosts.Count > 0
            && !options.AllowedHosts.Any(static host => AnyHostEntries.Contains(host.Trim(), StringComparer.Ordinal))
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{ExplicitAllowedHostsExtensions.AllowedHostsKey} is missing, empty or contains an entry that accepts every host "
                + "('*', '0.0.0.0' or '[::]'). Set it to the semicolon-separated host names this service answers to, or set "
                + $"{ExplicitAllowedHostsExtensions.AllowAnyHostKey} to true when another component validates the Host header "
                + "before requests reach this service.");
    }
}
