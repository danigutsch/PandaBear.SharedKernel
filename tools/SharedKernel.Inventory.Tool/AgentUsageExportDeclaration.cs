using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where the usage of a site's agent harnesses is collected and where its totals go.</summary>
/// <param name="OtlpUrl">The OTLP/HTTP metrics address, with its path; it holds no credential and is the only destination.</param>
/// <param name="Login">The login of the address, or <see langword="null"/> when it asks for none.</param>
/// <param name="Ledger">The full path of the directory that holds the ledger, the totals and the lock.</param>
internal sealed record AgentUsageExportDeclaration(Uri OtlpUrl, MetricsLogin? Login, string Ledger)
{
    /// <summary>Gets the file harnesses append their usage lines to.</summary>
    public string LedgerFile => Path.Join(Ledger, "usage.jsonl");

    /// <summary>Gets the file that holds the running totals.</summary>
    public string TotalsFile => Path.Join(Ledger, "totals.json");

    /// <summary>Gets the file an export holds open while it runs.</summary>
    public string LockFile => Path.Join(Ledger, "export.lock");

    /// <summary>Reads and validates the whole declaration before anything is read or sent.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    public static async Task<AgentUsageExportDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await DeclarationFile.Read(path, ["otlpUrl", "ledger"], ["login"], ct).ConfigureAwait(false);
        if (!Uri.TryCreate(Text(root["otlpUrl"]), UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https") || url.Host.Length == 0
            || url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
        {
            throw new FormatException("otlpUrl must be an http or https URL without credentials, query or fragment.");
        }

        return new(url, MetricsLogin.Read(root, url), Path.GetFullPath(Text(root["ledger"]), Path.GetDirectoryName(Path.GetFullPath(path))!));
    }
}
