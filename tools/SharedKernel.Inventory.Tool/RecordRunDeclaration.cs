using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where a lane's outcome is kept and pushed: the local state file, the metrics store's import URL and the name every series starts with.</summary>
/// <param name="PushUrl">The import URL of the metrics store; it holds no credential.</param>
/// <param name="StateFile">The full path of the local state file.</param>
/// <param name="Prefix">The name every series starts with.</param>
internal sealed record RecordRunDeclaration(Uri PushUrl, string StateFile, string Prefix)
{
    /// <summary>Reads and validates the whole declaration before anything is written or sent.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    internal static async Task<RecordRunDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "pushUrl", "stateFile"], ["prefix"], ct).ConfigureAwait(false);
        var prefix = root.TryGetValue("prefix", out var value) ? Text(value) : "apply_lane";
        if (!Uri.TryCreate(Text(root["pushUrl"]), UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https") || url.Host.Length == 0
            || url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0)
        {
            throw new FormatException("pushUrl must be an http or https URL without credentials, query or fragment.");
        }

        if (prefix.Length > 64 || !(char.IsAsciiLetter(prefix[0]) || prefix[0] == '_') || !prefix.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw new FormatException("prefix must be a metric name of at most 64 characters.");
        }

        return new(url, Path.GetFullPath(Text(root["stateFile"]), Path.GetDirectoryName(Path.GetFullPath(path))!), prefix);
    }
}
