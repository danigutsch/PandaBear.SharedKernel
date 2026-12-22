using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Preserves the server's other TSIG keys whenever its native whole-list setting changes.</summary>
internal static class DnsTransferKeys
{
    /// <summary>Writes a shared secret the way the server stores it.</summary>
    public static string Encode(string secret) => Convert.ToBase64String(Encoding.UTF8.GetBytes(secret));

    /// <summary>Reads the list, checks the selected key, and returns a replacement only when the selected key differs.</summary>
    /// <exception cref="InvalidDataException">The native administration response is incomplete or invalid.</exception>
    public static async Task<string?> Replacement(TechnitiumApi api, string key, string encoded, CancellationToken ct)
    {
        var reply = await api.Post("settings/get", [], ct).ConfigureAwait(false);
        var settings = reply["response"]?.AsObject() ?? throw Invalid();
        var entries = settings["tsigKeys"]?.AsArray() ?? throw Invalid();
        var retained = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matched = false;
        foreach (var item in entries)
        {
            var name = Field(item, "keyName");
            var secret = Field(item, "sharedSecret");
            var algorithm = Field(item, "algorithmName");
            if (!names.Add(name))
            {
                throw Invalid();
            }

            if (name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                matched = secret == encoded && algorithm.Equals("hmac-sha256", StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                // WHY: Refuse to overwrite a redacted or malformed unrelated entry.
                if (Convert.FromBase64String(secret).Length == 0)
                {
                    throw Invalid();
                }

                retained.Add(string.Join('|', name, secret, algorithm));
            }
        }

        retained.Add(string.Join('|', key, encoded, "hmac-sha256"));
        return matched ? null : string.Join('|', retained);
    }

    /// <summary>Rereads the whole list immediately before writing the selected key.</summary>
    public static async Task Ensure(TechnitiumApi api, string key, string encoded, CancellationToken ct)
    {
        if (await Replacement(api, key, encoded, ct).ConfigureAwait(false) is { } entries)
        {
            await api.Post("settings/set", new() { ["tsigKeys"] = entries }, ct).ConfigureAwait(false);
        }
    }

    private static string Field(JsonNode? item, string key)
        => (string?)item?[key] is { Length: > 0 } value && !value.Contains('|', StringComparison.Ordinal) ? value : throw Invalid();

    private static InvalidDataException Invalid() => new("Incomplete DNS transfer key settings.");
}
