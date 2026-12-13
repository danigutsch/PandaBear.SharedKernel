using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads which flow an Authentik page belongs to, so that no check hard-codes a flow slug.</summary>
internal static partial class AuthentikFlowPath
{
    /// <summary>Returns the slug of the flow whose page a location on the instance's own origin shows, or <see langword="null"/> when it shows none.</summary>
    /// <param name="page">The absolute location, which the caller has already pinned to the instance's origin.</param>
    internal static string? Slug(Uri page) => Pattern().Match(page.AbsolutePath) is { Success: true } match ? match.Groups[1].Value : null;

    /// <summary>Returns the API path that runs a flow and continues at the instance's start page.</summary>
    /// <param name="slug">The flow slug.</param>
    internal static string Executor(string slug) => Executor(slug, "next=%2F");

    /// <summary>Returns the API path that runs a flow.</summary>
    /// <param name="slug">The flow slug.</param>
    /// <param name="query">The encoded query of the page that the flow was reached through.</param>
    internal static string Executor(string slug, string query) => $"/api/v3/flows/executor/{slug}/?query=" + Uri.EscapeDataString(query);

    /// <summary>Returns whether a location is a flow executor, so that a redirect between two stages can be told from one that leaves the flow.</summary>
    /// <param name="location">The absolute location.</param>
    internal static bool IsExecutor(Uri location) => location.AbsolutePath.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal);

    [GeneratedRegex("^/if/flow/([a-zA-Z0-9_-]+)/$", RegexOptions.None, 1000)]
    private static partial Regex Pattern();
}
