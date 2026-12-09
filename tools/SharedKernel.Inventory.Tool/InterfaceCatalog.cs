using System.Net;
using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared endpoints and resolvers of the machine-readable interface, validated before anything is rendered.</summary>
/// <param name="Endpoints">The endpoints in declared order.</param>
/// <param name="Resolvers">The addresses that DHCP hands out, primary first.</param>
internal sealed partial record InterfaceCatalog(IReadOnlyList<InterfaceEndpoint> Endpoints, IReadOnlyList<string> Resolvers)
{
    private const int MaxEndpoints = 500;

    /// <summary>Reads the endpoint declaration and the DHCP scope.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="declaration">The declared files.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="FormatException">An endpoint has an unknown field or a duplicate name, a credential holds more than names, or the scope has no resolver.</exception>
    internal static async Task<InterfaceCatalog> Read(string directory, InterfaceDeclaration declaration, CancellationToken ct)
    {
        var items = await GeneratorInputs.ListField(directory, declaration.Endpoints, "lab_interface", ct).ConfigureAwait(false);
        if (items.Count is 0 or > MaxEndpoints)
        {
            throw new FormatException("lab_interface must list between 1 and 500 endpoints.");
        }

        var endpoints = items.Select(Endpoint).ToArray();
        if (endpoints.Select(static endpoint => endpoint.Name).Distinct(StringComparer.Ordinal).Count() != endpoints.Length)
        {
            throw new FormatException("lab_interface lists an endpoint name twice.");
        }

        var dhcp = await GeneratorInputs.Yaml(directory, declaration.DhcpFile, ct).ConfigureAwait(false);
        var servers = Walk(dhcp, "technitium_dhcp", "scope", "dns_servers");
        var resolvers = GeneratorMapping.List(servers, "dns_servers").Select(Resolver).ToArray();
        return resolvers.Length > 0 ? new InterfaceCatalog(endpoints, resolvers) : throw new FormatException("The DHCP scope names no resolver.");
    }

    private static YamlValue Walk(YamlValue root, params string[] path)
    {
        var node = root;
        foreach (var key in path)
        {
            node = GeneratorMapping.Find(node, key) ?? throw new FormatException($"The DHCP file lacks '{key}'.");
        }

        return node;
    }

    private static string Resolver(YamlValue node)
        => GeneratorValues.Line(node, "A resolver") is var text && IPAddress.TryParse(text, out _) ? text : throw new FormatException("A resolver must be an IP address.");

    private static InterfaceEndpoint Endpoint(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "A lab_interface entry", ["name", "host", "protocol"], ["path", "credential", "note"]);
        var name = GeneratorValues.Identifier(fields["name"], "name");
        var path = fields.TryGetValue("path", out var value) ? GeneratorValues.Line(value, $"{name}: path") : "/";
        if (!UrlPath().IsMatch(path))
        {
            throw new FormatException($"{name}: path must start with a slash and hold only URL path characters.");
        }

        var note = fields.TryGetValue("note", out var text) ? string.Join(' ', GeneratorValues.Block(text, $"{name}: note").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : null;
        return new(name, GeneratorValues.Label(fields["host"], $"{name}: host"), path, GeneratorValues.Identifier(fields["protocol"], $"{name}: protocol"),
            fields.TryGetValue("credential", out var credential) ? Credential(name, credential) : null, note);
    }

    private static List<KeyValuePair<string, string>> Credential(string name, YamlValue node)
    {
        var kind = node.Entries.FirstOrDefault(static entry => entry.Key.Text == "kind").Value;
        var (required, optional) = kind?.Text switch
        {
            "sops_key" => (new[] { "kind" }, new[] { "key", "key_pattern" }),
            "minted_token" => (["kind", "mint"], []),
            "ssh_key" => (["kind"], Array.Empty<string>()),
            _ => throw new FormatException($"{name}: credential.kind must be sops_key, minted_token or ssh_key.")
        };
        var fields = GeneratorMapping.Read(node, $"{name}: credential", required, optional);
        if (kind.Text == "sops_key" && fields.Count != 2)
        {
            throw new FormatException($"{name}: a sops_key credential names exactly one of key or key_pattern.");
        }

        var result = new List<KeyValuePair<string, string>>();
        foreach (var (key, field) in node.Entries.Select(static entry => (entry.Key.Text, entry.Value)))
        {
            var text = GeneratorValues.Line(field, $"{name}: credential.{key}");
            result.Add(new(key, key == "mint" ? MintName().IsMatch(text) ? text : throw Invalid(name, key) : key == "kind" || ReferenceName().IsMatch(text) ? text : throw Invalid(name, key)));
        }

        return result;
    }

    private static FormatException Invalid(string name, string key) => new($"{name}: credential.{key} must name a lane or a key, never hold a value.");

    [GeneratedRegex("^/[A-Za-z0-9._~!$&'()*+,;=:@%/-]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlPath();

    [GeneratedRegex("^[A-Za-z0-9_.*?-]{1,128}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ReferenceName();

    [GeneratedRegex("^[A-Za-z0-9_. -]{1,128}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MintName();
}
