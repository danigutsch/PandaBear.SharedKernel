using System.Globalization;

namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>
/// Carries the numeric version of a record as a strong entity tag: the <c>ETag</c> of a read, which the client sends back in <c>If-Match</c>
/// on the next write. Check it there with <see cref="IfMatchCondition.Matches(long)"/>.
/// </summary>
public static class VersionEntityTag
{
    /// <summary>Formats a version as a strong entity tag.</summary>
    /// <param name="version">The version of the record.</param>
    /// <returns>The quoted entity tag, for example <c>"3"</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is negative.</exception>
    public static string Format(long version)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);

        return string.Create(CultureInfo.InvariantCulture, $"\"{version}\"");
    }
}
