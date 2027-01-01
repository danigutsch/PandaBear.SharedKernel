using System.Data.Common;

namespace SharedKernel.SiteAppHost.Testing;

/// <summary>Private test-process handover of two disposable Compose projects and two retained refusal results.</summary>
internal sealed class SyncthingDeployment(SyncthingRuntime runtime, string root, string first, string second, string unpinned, string mismatched)
{
    /// <summary>Gets the engine client on the fixture bridge.</summary>
    public SyncthingRuntime Runtime { get; } = runtime;
    /// <summary>Gets the private directory containing both published projects.</summary>
    public string Root { get; } = root;
    /// <summary>Gets the first native container ID.</summary>
    public string First { get; } = first;
    /// <summary>Gets the second native container ID.</summary>
    public string Second { get; } = second;
    /// <summary>Gets the stopped container with the untrusted certificate.</summary>
    public string Unpinned { get; } = unpinned;
    /// <summary>Gets the stopped container with the mismatched key.</summary>
    public string Mismatched { get; } = mismatched;

    /// <summary>Serializes the isolated state into the CI owner's private ready file.</summary>
    public string HandOver() => new DbConnectionStringBuilder
    {
        ["Network"] = Runtime.Network,
        ["Root"] = Root,
        ["First"] = First,
        ["Second"] = Second,
        ["Unpinned"] = Unpinned,
        ["Mismatched"] = Mismatched
    }.ConnectionString;

    /// <summary>Receives an existing fixture. A malformed handover fails before any native operation.</summary>
    /// <exception cref="FormatException"><paramref name="value"/> is not a valid deployment handover.</exception>
    public static SyncthingDeployment Read(string value)
    {
        var fields = new DbConnectionStringBuilder { ConnectionString = value };
        var network = (string)fields["Network"];
        var root = (string)fields["Root"];
        var first = (string)fields["First"];
        var second = (string)fields["Second"];
        var unpinned = (string)fields["Unpinned"];
        var mismatched = (string)fields["Mismatched"];
        string[] containers = [first, second, unpinned, mismatched];
        if (fields.Count != 6 || !network.StartsWith("st-", StringComparison.Ordinal) || !Guid.TryParseExact(network.AsSpan(3), "N", out _)
            || !Path.IsPathFullyQualified(root) || Path.GetDirectoryName(root) != Path.TrimEndingDirectorySeparator(Path.GetTempPath())
            || !Path.GetFileName(root).StartsWith("site-syncthing-", StringComparison.Ordinal)
            || !containers.All(IsContainerId) || containers.Distinct(StringComparer.Ordinal).Count() != containers.Length)
        {
            throw new FormatException("Invalid isolated Syncthing deployment handover.");
        }

        return new SyncthingDeployment(new SyncthingRuntime(network), root, first, second, unpinned, mismatched);
    }

    private static bool IsContainerId(string id) => id.Length is >= 12 and <= 64 && id.All(char.IsAsciiHexDigit);
}
