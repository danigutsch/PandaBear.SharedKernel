using System.Text.Json.Serialization;

namespace SharedKernel.Packages;

/// <summary>The parts of the crates.io and npm registry answers that the release source reads. Unknown properties are ignored.</summary>
internal static class RegistryWire
{
    /// <summary>The crates.io answer for a crate.</summary>
    /// <param name="Crate">The <c>crate</c>.</param>
    internal sealed record CrateAnswer([property: JsonPropertyName("crate")] CrateInfo? Crate);

    /// <summary>The crate fields that the release source reads.</summary>
    /// <param name="MaxStableVersion">The <c>max_stable_version</c>: the newest version that is not a prerelease.</param>
    internal sealed record CrateInfo([property: JsonPropertyName("max_stable_version")] string? MaxStableVersion);

    /// <summary>The crates.io answer for one crate version.</summary>
    /// <param name="Version">The <c>version</c>.</param>
    internal sealed record CrateVersionAnswer([property: JsonPropertyName("version")] CrateVersionInfo? Version);

    /// <summary>The crate version fields that the release source reads.</summary>
    /// <param name="CreatedAt">The <c>created_at</c> time of the publication.</param>
    internal sealed record CrateVersionInfo([property: JsonPropertyName("created_at")] string? CreatedAt);

    /// <summary>The npm registry answer for a package.</summary>
    /// <param name="DistTags">The <c>dist-tags</c>, such as <c>latest</c>, by tag name.</param>
    /// <param name="Time">The publication <c>time</c> of each version, by version.</param>
    internal sealed record NpmAnswer(
        [property: JsonPropertyName("dist-tags")] Dictionary<string, string>? DistTags,
        [property: JsonPropertyName("time")] Dictionary<string, string>? Time);
}
