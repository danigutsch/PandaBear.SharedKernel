using System.Buffers;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Checks <see cref="ConsentOptions"/> when the host starts; a failure names the setting, never a configured value. It also takes the
/// <see cref="PrivacyCatalog"/>, so two declarations that claim one cookie stop the host here.
/// </summary>
internal sealed class ConsentOptionsValidator(PrivacyCatalog catalog) : IValidateOptions<ConsentOptions>
{
    private static readonly SearchValues<char> InvalidCookieNameCharacters = SearchValues.Create(" \t\r\n;=,\"\\");
    private static readonly SearchValues<char> NoticeVersionCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    /// <summary>Tells whether a text can be a cookie name.</summary>
    /// <param name="name">The text.</param>
    /// <returns><see langword="true"/> when it is not blank and has no character that a cookie name cannot have.</returns>
    public static bool IsCookieName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && !name.AsSpan().ContainsAny(InvalidCookieNameCharacters) && !name.Any(char.IsControl);

    /// <summary>Tells whether a lifetime is allowed.</summary>
    /// <param name="lifetime">The lifetime.</param>
    /// <returns><see langword="true"/> when it is greater than zero and at most <see cref="ConsentOptions.MaximumLifetime"/>.</returns>
    public static bool IsLifetime(TimeSpan lifetime) => lifetime > TimeSpan.Zero && lifetime <= ConsentOptions.MaximumLifetime;

    /// <summary>Tells whether a text can be a notice version.</summary>
    /// <param name="version">The text.</param>
    /// <returns><see langword="true"/> for 1 to 64 ASCII letters, digits, <c>.</c>, <c>_</c> or <c>-</c>.</returns>
    public static bool IsNoticeVersion(string version) =>
        version.Length is >= 1 and <= 64 && !version.AsSpan().ContainsAnyExcept(NoticeVersionCharacters);

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ConsentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!IsCookieName(options.CookieName))
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.CookieName)} must be a cookie name without white space, ';', '=', ',', '\"' or '\\'.");
        }

        if (!IsLifetime(options.Lifetime))
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.Lifetime)} must be greater than zero and at most {ConsentOptions.MaximumLifetime}.");
        }

        if (!IsPrefix(options.EndpointPrefix))
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.EndpointPrefix)} must start with '/', have no trailing '/', and be a plain local path.");
        }

        if (!LocalUrl.IsLocalPath(options.DefaultReturnPath))
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.DefaultReturnPath)} must be a local path that starts with a single '/'.");
        }

        if (options.NoticeVersion is not null && !IsNoticeVersion(options.NoticeVersion))
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.NoticeVersion)} must have 1 to 64 letters, digits, '.', '_' or '-'.");
        }

        if (options.RecordTimeout <= TimeSpan.Zero || options.RecordTimeout > ConsentOptions.MaximumRecordTimeout)
        {
            return ValidateOptionsResult.Fail($"{nameof(ConsentOptions.RecordTimeout)} must be greater than zero and at most {ConsentOptions.MaximumRecordTimeout}.");
        }

        return catalog.Covers(options.CookieName)?.Feature == ConsentHostApplicationBuilderExtensions.FeatureName
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{nameof(ConsentOptions.CookieName)} is not declared as the consent cookie of the privacy catalog.");
    }

    private static bool IsPrefix(string? prefix) =>
        LocalUrl.IsLocalPath(prefix) && prefix!.Length > 1 && prefix[^1] != '/';
}
