using System.Net;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where a recovery controller pushes its heartbeat and result, and which services may report: the status page origin, the credential reference and the names.</summary>
/// <param name="Origin">The origin of the status page; https, or http only on a loopback address.</param>
/// <param name="TokenRef">The name of the environment variable that holds the external-endpoint token.</param>
/// <param name="Group">The group that every external endpoint of the recovery belongs to.</param>
/// <param name="Services">The only service names that may report.</param>
/// <param name="Address">The address to connect to instead of resolving the origin's host, or <see langword="null"/>; the certificate is still checked against the host.</param>
internal sealed record HeartbeatDeclaration(Uri Origin, string TokenRef, string Group, IReadOnlyList<string> Services, IPAddress? Address)
{
    /// <summary>Reads and validates the whole declaration before any credential is resolved.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown, duplicated or malformed.</exception>
    internal static async Task<HeartbeatDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "endpoint", "tokenRef", "services"], ["group", "address"], ct).ConfigureAwait(false);
        var services = Items(root["services"]).Select(static node => Segment(node, "A service")).ToList();
        if (services.Count is 0 or > 16 || services.Distinct(StringComparer.Ordinal).Count() != services.Count)
        {
            throw new FormatException("Declare between one and sixteen distinct services.");
        }

        var group = root.TryGetValue("group", out var value) ? Segment(value, "group") : "recovery";
        var address = root.TryGetValue("address", out var pinned) ? ParseAddress(Text(pinned)) : null;
        return new(SmokeDeclaration.Origin(root["endpoint"]), SmokeDeclaration.Reference(root["tokenRef"]), group, services, address);
    }

    private static string Segment(ConfigurationFiles.Yaml.YamlValue node, string what)
        => Text(node) is { Length: <= 64 } text && text.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-') ? text : throw new FormatException($"{what} is invalid.");

    private static IPAddress ParseAddress(string text)
        => IPAddress.TryParse(text, out var address) && address.ToString() == text ? address : throw new FormatException("address must be an IP address in canonical form.");
}
