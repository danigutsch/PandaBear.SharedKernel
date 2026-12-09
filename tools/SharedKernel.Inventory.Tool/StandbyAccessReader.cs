namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration of the access policy of a site's standby host.</summary>
internal static class StandbyAccessReader
{
    private static readonly string[] EntryNames = ["expectBind", "type", "publishedAs", "reason", "tls", "remoteHumanAccess", "publicIngress", "stack", "envKey", "variable", "file", "listenFlag"];

    /// <summary>Reads and validates the whole declaration.</summary>
    /// <exception cref="FormatException">The declaration is incomplete, ambiguous or holds an unknown or invalid value.</exception>
    internal static async Task<StandbyAccessDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await AccessDeclarationFile.Root(path, ["observed", "serviceTypes", "tlsModes", "bindKeys", "policy"], [], ct).ConfigureAwait(false);
        var policy = PolicyNodes.Object(PolicyNodes.Get(root, "policy"), "policy");
        if (policy.Count == 0)
        {
            throw new FormatException("The declaration has no policy entries, so nothing would be proven.");
        }

        foreach (var entry in policy.Select(pair => pair.Value).OfType<System.Text.Json.Nodes.JsonObject>())
        {
            PolicyNodes.Exact(entry, "A policy entry", [], EntryNames);
        }

        var modes = PolicyNodes.Array(PolicyNodes.Get(root, "tlsModes"), "tlsModes").Select(item => PolicyNodes.Required(item, "A TLS mode")).ToArray();
        var keys = PolicyNodes.Object(PolicyNodes.Get(root, "bindKeys"), "bindKeys");
        PolicyNodes.Exact(keys, "bindKeys", ["suffix"], ["numbered"]);
        return modes.Length == 0
            ? throw new FormatException("tlsModes must name at least one value.")
            : new(
                new(Path.GetDirectoryName(Path.GetFullPath(path))!, AccessDeclarationFile.Reference(PolicyNodes.Get(root, "observed"), "observed")),
                ServiceVocabulary.Read(PolicyNodes.Get(root, "serviceTypes")),
                modes,
                new(PolicyNodes.Required(PolicyNodes.Get(keys, "suffix"), "bindKeys.suffix"), keys.ContainsKey("numbered") && PolicyNodes.Kind(PolicyNodes.Get(keys, "numbered")) is System.Text.Json.JsonValueKind.True),
                policy);
    }
}
