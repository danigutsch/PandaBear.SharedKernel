using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>
/// Checks the <see cref="UmamiPageViewTargetOptions"/> of one connection name when the host starts; a failure names the configuration key
/// or the setting, never a configured value. <see cref="UmamiPageViewTargetOptions.RequireConsent"/> and
/// <see cref="UmamiPageViewTargetOptions.Retention"/> must be what the target and its declaration were registered with, so a setting
/// that reads as asking for consent can never be one that does not.
/// </summary>
/// <param name="connectionName">The connection name, which is also the options name.</param>
/// <param name="registeredRequireConsent">The <see cref="UmamiPageViewTargetOptions.RequireConsent"/> the target was registered with.</param>
/// <param name="registeredRetention">The <see cref="UmamiPageViewTargetOptions.Retention"/> the declaration was registered with.</param>
internal sealed class UmamiPageViewTargetOptionsValidator(string connectionName, bool registeredRequireConsent, RetentionPeriod? registeredRetention) : IValidateOptions<UmamiPageViewTargetOptions>
{
    private const string HeaderTokenSymbols = "!#$%&'*+-.^_`|~";

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, UmamiPageViewTargetOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(name, connectionName, StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Skip;
        }

        if (UmamiConnection.Parse(options.ConnectionString) is null)
        {
            return ValidateOptionsResult.Fail(
                $"Set ConnectionStrings:{connectionName} to {UmamiConnection.EndpointKey}=<the absolute http or https base address of Umami, without user info, query or fragment>;"
                + $"{UmamiConnection.WebsiteIdKey}=<the id of the website in Umami, a GUID>, or leave it out to send no page views to Umami.");
        }

        if (string.IsNullOrEmpty(options.ClientIpHeader) || !options.ClientIpHeader.All(IsHeaderTokenCharacter))
        {
            return ValidateOptionsResult.Fail($"{nameof(UmamiPageViewTargetOptions.ClientIpHeader)} must be an HTTP header name, such as X-Forwarded-For.");
        }

        if (options.Retention is { IsPositive: false })
        {
            return ValidateOptionsResult.Fail($"{nameof(UmamiPageViewTargetOptions.Retention)} must be greater than zero, or null to declare no period.");
        }

        if (options.RequireConsent != registeredRequireConsent)
        {
            return ValidateOptionsResult.Fail(RegisteredElsewhere(nameof(UmamiPageViewTargetOptions.RequireConsent)));
        }

        if (options.Retention != registeredRetention)
        {
            return ValidateOptionsResult.Fail(RegisteredElsewhere(nameof(UmamiPageViewTargetOptions.Retention)));
        }

        return ValidateOptionsResult.Success;
    }

    private static string RegisteredElsewhere(string setting) =>
        $"{setting} is not the value the Umami target and its privacy declaration were registered with; set it only in {nameof(UmamiPageViewBuilderExtensions.AddUmami)}(configure: ...), not in a later Configure.";

    private static bool IsHeaderTokenCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || HeaderTokenSymbols.Contains(character, StringComparison.Ordinal);
}
