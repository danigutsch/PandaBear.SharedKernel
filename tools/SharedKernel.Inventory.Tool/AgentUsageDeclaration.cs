namespace SharedKernel.Inventory.Tool;

/// <summary>Where a site keeps the token counters of its agent harnesses, and what each harness calls them.</summary>
/// <param name="MetricsUrl">The origin of the metrics store.</param>
/// <param name="Login">The login of the store, or <see langword="null"/> when it asks for none.</param>
/// <param name="Harnesses">The harnesses to report, in declared order.</param>
internal sealed record AgentUsageDeclaration(Uri MetricsUrl, MetricsLogin? Login, IReadOnlyList<AgentUsageHarness> Harnesses)
{
    /// <summary>Reads and validates the whole declaration before anything is asked of a store.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    public static async Task<AgentUsageDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await DeclarationFile.Read(path, ["metricsUrl", "harnesses"], ["login"], ct).ConfigureAwait(false);
        var harnesses = SiteDeclarationFields.Items(root["harnesses"]).Select(AgentUsageHarness.Read).ToArray();
        if (harnesses.Length == 0 || harnesses.DistinctBy(static harness => harness.Name, StringComparer.Ordinal).Count() != harnesses.Length)
        {
            throw new FormatException("harnesses must list at least one harness, each with its own name.");
        }

        var url = DrillDeclaration.Url(root["metricsUrl"]);
        return new(url, MetricsLogin.Read(root, url), harnesses);
    }
}
