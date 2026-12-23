namespace SharedKernel.AspNetCore.Consent;

/// <summary>Decides whether a text is a path inside this site, so a redirect to it cannot leave the site.</summary>
internal static class LocalUrl
{
    private const int MaximumLength = 2048;

    /// <summary>Tells whether <paramref name="value"/> is a plain local path such as <c>/tours?x=1</c>.</summary>
    /// <param name="value">The text from the request.</param>
    /// <returns><see langword="false"/> for an absolute or scheme-relative address, a backslash, a control character, or an empty text.</returns>
    public static bool IsLocalPath(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaximumLength || value[0] != '/')
        {
            return false;
        }

        if (value.Length > 1 && value[1] is '/' or '\\')
        {
            return false;
        }

        foreach (var character in value)
        {
            if (char.IsControl(character) || character == '\\')
            {
                return false;
            }
        }

        return true;
    }
}
