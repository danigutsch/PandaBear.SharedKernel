using System.CommandLine;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Validates an explicit site transfer pair and exports its native locators without resolving credentials.</summary>
internal static class DnsTransferDeclaration
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Reads one bounded site declaration and writes its validated fields for the controller.</summary>
    internal static async Task<int> Describe(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(path, 1_048_576, ct).ConfigureAwait(false) ?? throw Invalid();
            var start = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            var site = Read(YamlDocument.Read(Utf8.GetString(bytes, start, bytes.Length - start)));
            await io.Output.WriteLineAsync(site.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or FormatException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid DNS transfer site declaration or locator.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    /// <exception cref="FormatException">The site does not identify a distinct pair and three unique credential references.</exception>
    private static JsonObject Read(YamlValue root)
    {
        var site = Fields(root, "version", "records", "secrets", "primary", "secondary", "transfer");
        var version = site["version"];
        var records = Text(site["records"]);
        var secrets = Text(site["secrets"]);
        if (!version.IsPlain || Text(version) != "1" || !RepositoryPath.IsValid(records) || !RepositoryPath.IsValid(secrets))
        {
            throw Invalid();
        }

        var primary = Role(site["primary"]);
        var secondary = Role(site["secondary"]);
        var transfer = Fields(site["transfer"], "keyName", "secretRef");
        var key = Text(transfer["keyName"]);
        var secret = Text(transfer["secretRef"]);
        var pair = new DnsTransferPair(primary["api"]!.GetValue<string>(), secondary["api"]!.GetValue<string>(),
            primary["address"]!.GetValue<string>(), secondary["address"]!.GetValue<string>(), key,
            primary["user"]!.GetValue<string>(), secondary["user"]!.GetValue<string>());
        var references = new HashSet<string>(StringComparer.Ordinal) { primary["passwordRef"]!.GetValue<string>(), secondary["passwordRef"]!.GetValue<string>(), secret };
        if (!pair.IsValid() || references.Count != 3)
        {
            throw Invalid();
        }

        return new JsonObject
        {
            ["version"] = 1,
            ["records"] = records,
            ["secrets"] = secrets,
            ["primary"] = primary,
            ["secondary"] = secondary,
            ["transfer"] = new JsonObject { ["keyName"] = key, ["secretRef"] = secret }
        };
    }

    private static JsonObject Role(YamlValue node)
    {
        var fields = Fields(node, "api", "address", "user", "passwordRef");
        return new JsonObject { ["api"] = Text(fields["api"]), ["address"] = Text(fields["address"]), ["user"] = Text(fields["user"]), ["passwordRef"] = Text(fields["passwordRef"]) };
    }

    /// <exception cref="FormatException">The mapping is tagged, incomplete, duplicated or contains an unknown name.</exception>
    private static Dictionary<string, YamlValue> Fields(YamlValue node, params ReadOnlySpan<string> keys)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null || node.Entries.Count != keys.Length)
        {
            throw Invalid();
        }

        var result = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var name = Text(key);
            if (!keys.Contains(name) || !result.TryAdd(name, value))
            {
                throw Invalid();
            }
        }

        return result;
    }

    /// <exception cref="FormatException">A declaration field must contain a usable scalar value.</exception>
    private static string Text(YamlValue value)
        => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && !string.IsNullOrWhiteSpace(value.Text)
            && !value.Text.Any(char.IsControl) && !(value.IsPlain && value.Text is "~" or "null" or "Null" or "NULL") ? value.Text : throw Invalid();

    private static FormatException Invalid() => new("Invalid transfer declaration.");
}
