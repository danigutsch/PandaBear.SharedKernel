using SharedKernel.Results;

namespace SharedKernel.Installer;

/// <summary>Generates the public GRUB boot argument for an HTTPS NoCloud seed directory.</summary>
public static class NoCloudSource
{
    /// <summary>Renders the NoCloud source argument that GRUB passes to the kernel.</summary>
    /// <param name="address">Public HTTPS directory URL with a trailing slash.</param>
    /// <returns>The quoted boot argument or a validation error.</returns>
    public static Result<string> Render(string address)
    {
        if (string.IsNullOrEmpty(address) || !Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || address[^1] != '/'
            || !address.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '/' or ':' or '-' or '_' or '~' or '%'))
        {
            return SeedTemplate.Invalid("address", "Supply a public HTTPS directory URL without credentials, query or fragment.");
        }

        return Result.Ok("'ds=nocloud;s=" + uri.AbsoluteUri + "'");
    }
}
