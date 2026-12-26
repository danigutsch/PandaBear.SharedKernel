using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.Android;

/// <summary>Compares the addresses from which apps are installed.</summary>
internal static class SourceUrl
{
    /// <summary>Returns the address in the form that is compared, without a trailing slash.</summary>
    /// <exception cref="InvalidOperationException">The text is not an http or https address without user information.</exception>
    public static string Normalize(string value, string description) =>
        TryNormalize(value, out var normalized) ? normalized : throw new InvalidOperationException($"{description}: the source must be an http or https address without user information.");

    /// <summary>Returns the address in the form that is compared.</summary>
    public static bool TryNormalize(string? value, [NotNullWhen(true)] out string? normalized)
    {
        normalized = Uri.TryCreate(value, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) && address.UserInfo.Length == 0
            ? address.AbsoluteUri.TrimEnd('/')
            : null;
        return normalized is not null;
    }
}
