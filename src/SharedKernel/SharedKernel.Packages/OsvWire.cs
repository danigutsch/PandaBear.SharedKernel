using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharedKernel.Packages;

/// <summary>The parts of the OSV API messages that the adapter reads or writes. Unknown properties are ignored.</summary>
internal static class OsvWire
{
    /// <summary>The body of a <c>querybatch</c> request.</summary>
    /// <param name="Queries">The <c>queries</c>: one per package version.</param>
    internal sealed record BatchRequest([property: JsonPropertyName("queries")] List<Query> Queries);

    /// <summary>One query of a batch: the advisories that affect one package version.</summary>
    /// <param name="Package">The <c>package</c> to query.</param>
    /// <param name="Version">The <c>version</c> to query.</param>
    /// <param name="PageToken">The <c>page_token</c> of the next page, or <see langword="null"/> for the first page.</param>
    internal sealed record Query(
        [property: JsonPropertyName("package")] PackageRef Package,
        [property: JsonPropertyName("version")] string Version,
        [property: JsonPropertyName("page_token")] string? PageToken);

    /// <summary>A package named within its ecosystem.</summary>
    /// <param name="Name">The package <c>name</c>.</param>
    /// <param name="Ecosystem">The <c>ecosystem</c>, such as <c>NuGet</c>.</param>
    internal sealed record PackageRef(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("ecosystem")] string Ecosystem);

    /// <summary>The answer to a <c>querybatch</c> request.</summary>
    /// <param name="Results">The <c>results</c>, in the order of the queries.</param>
    internal sealed record BatchResponse([property: JsonPropertyName("results")] List<BatchResult>? Results);

    /// <summary>The answer to one query of a batch.</summary>
    /// <param name="Vulns">The <c>vulns</c> that affect the queried version.</param>
    /// <param name="NextPageToken">The <c>next_page_token</c> when more advisories follow, otherwise <see langword="null"/>.</param>
    internal sealed record BatchResult(
        [property: JsonPropertyName("vulns")] List<VulnerabilityRef>? Vulns,
        [property: JsonPropertyName("next_page_token")] string? NextPageToken);

    /// <summary>An advisory named in a batch answer, which carries only its identifier.</summary>
    /// <param name="Id">The advisory <c>id</c>.</param>
    internal sealed record VulnerabilityRef([property: JsonPropertyName("id")] string? Id);

    /// <summary>A whole advisory, as the <c>vulns/{id}</c> endpoint returns it.</summary>
    /// <param name="Id">The advisory <c>id</c>.</param>
    /// <param name="Withdrawn">The <c>withdrawn</c> time when the advisory was retracted, otherwise <see langword="null"/>.</param>
    /// <param name="Severity">The <c>severity</c> scores.</param>
    /// <param name="Affected">The <c>affected</c> packages and their versions.</param>
    /// <param name="DatabaseSpecific">The <c>database_specific</c> fields of the source database.</param>
    internal sealed record Vulnerability(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("withdrawn")] string? Withdrawn,
        [property: JsonPropertyName("severity")] List<SeverityEntry>? Severity,
        [property: JsonPropertyName("affected")] List<Affected>? Affected,
        [property: JsonPropertyName("database_specific")] DatabaseSpecific? DatabaseSpecific);

    /// <summary>One severity score of an advisory.</summary>
    /// <param name="Type">The score <c>type</c>, such as <c>CVSS_V3</c>.</param>
    /// <param name="Score">The <c>score</c>, such as a CVSS vector.</param>
    internal sealed record SeverityEntry(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("score")] string? Score);

    /// <summary>A package that an advisory affects.</summary>
    /// <param name="Package">The affected <c>package</c>.</param>
    /// <param name="Versions">The affected <c>versions</c>, listed one by one.</param>
    /// <param name="Ranges">The affected version <c>ranges</c>.</param>
    internal sealed record Affected(
        [property: JsonPropertyName("package")] PackageRef? Package,
        [property: JsonPropertyName("versions")] List<string>? Versions,
        [property: JsonPropertyName("ranges")] List<Range>? Ranges);

    /// <summary>A range of affected versions, given as events in version order.</summary>
    /// <param name="Type">The range <c>type</c>, such as <c>ECOSYSTEM</c> or <c>SEMVER</c>.</param>
    /// <param name="Events">The <c>events</c> that open and close the range.</param>
    internal sealed record Range(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("events")] List<RangeEvent?>? Events);

    /// <summary>One event of a range; exactly one of its values is set.</summary>
    /// <param name="Introduced">The version that <c>introduced</c> the vulnerability.</param>
    /// <param name="Fixed">The version that <c>fixed</c> it.</param>
    /// <param name="LastAffected">The <c>last_affected</c> version.</param>
    /// <param name="Limit">The <c>limit</c> above which the range does not apply.</param>
    internal sealed record RangeEvent(
        [property: JsonPropertyName("introduced")] string? Introduced,
        [property: JsonPropertyName("fixed")] string? Fixed,
        [property: JsonPropertyName("last_affected")] string? LastAffected,
        [property: JsonPropertyName("limit")] string? Limit);

    /// <summary>The fields that the source database adds to an advisory.</summary>
    /// <param name="Severity">The database's own <c>severity</c>, kept raw because databases spell it differently.</param>
    internal sealed record DatabaseSpecific([property: JsonPropertyName("severity")] JsonElement? Severity);
}
