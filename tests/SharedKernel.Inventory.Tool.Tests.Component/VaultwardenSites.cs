using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.CodeAnalysis;
using SharedKernel.Testing.Http;
using SharedKernel.Cryptography;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the declaration and the encrypted-store reader that unit-level vault tests need.</summary>
internal static class VaultwardenSites
{
    private const string ClientDisposesHandler = "The client owns and disposes the handler.";

    /// <summary>Builds a declaration with the given items.</summary>
    public static VaultwardenSite Site(params VaultwardenItem[] items)
        => new(new Uri("https://vault.example.test"), "device", "sync@example.test", "Sync", "MASTER_REF", null, new BitwardenKdf(true, 2, 16, 1), 1024, false, "Home", false, "Shared", items);

    /// <summary>Builds a reader of the given values.</summary>
    public static Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> Stored(params (string Reference, string Value)[] values)
        => (reference, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf(Encoding.UTF8.GetBytes(values.First(item => item.Reference == reference.ToString()).Value))));

    /// <summary>Resolves a declaration whose single item value holds the given number of bytes.</summary>
    public static async Task<Result<VaultwardenValues>> OfLength(int length)
        => await VaultwardenValues.Resolve(Site(new VaultwardenItem("alpha", VaultwardenItemKind.Login, "a.sops.yaml#alpha", null, null, null, null, false)), static _ => "master",
            (_, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf(Enumerable.Repeat((byte)'a', length).ToArray()))), TestContext.Current.CancellationToken);

    /// <summary>Counts the overwritten buffers by length, calling every RSA key a big one because its encoding varies by a byte or two.</summary>
    public static string Summary(List<(int Length, bool Zero)> wipes)
        => string.Join(",", wipes.GroupBy(static item => item.Length > 1000 ? -1 : item.Length).OrderBy(static group => group.Key == -1 ? int.MaxValue : group.Key)
            .Select(static group => (group.Key == -1 ? "big" : group.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "x" + group.Count()));

    /// <summary>Builds a decrypted live item.</summary>
    public static VaultwardenCipher Cipher(string name, int type, BitwardenKey key, bool ownsKey = false, string? username = null, string? password = null, string[]? uris = null, string? notes = null,
        (string Name, string Value, int Type)[]? fields = null, JsonObject? raw = null)
        => new(raw ?? [], key, ownsKey)
        {
            Id = "id-" + name,
            Type = type,
            Name = name,
            Collections = ["c1"],
            Username = username,
            Password = password,
            Uris = uris ?? [],
            Notes = notes,
            Fields = fields ?? []
        };

    /// <summary>Returns a copy of the document in which every encrypted string is replaced by its text.</summary>
    public static JsonNode? Plain(JsonNode? node, BitwardenKey key)
        => node switch
        {
            JsonObject obj => new JsonObject(obj.Select(pair => KeyValuePair.Create(pair.Key, Plain(pair.Value, key)))),
            JsonArray array => new JsonArray([.. array.Select(item => Plain(item, key))]),
            JsonValue value when value.TryGetValue<string>(out var text) && text.StartsWith("2.", StringComparison.Ordinal) => JsonValue.Create("«" + BitwardenEncString.DecryptText(text, key) + "»"),
            null => null,
            _ => node.DeepClone()
        };

    /// <summary>Creates a key whose halves differ.</summary>
    public static BitwardenKey Key() => new(Enumerable.Range(1, 64).Select(static i => (byte)i).ToArray());

    /// <summary>Declares a login.</summary>
    public static VaultwardenItem Login(string? username = null, string? uri = null, string? notes = null, bool seedOnly = false)
        => new("n", VaultwardenItemKind.Login, "f#k", username, uri, notes, null, seedOnly);

    /// <summary>Declares a note.</summary>
    public static VaultwardenItem Note(string? notes = null, bool seedOnly = false, string? username = null, string? uri = null)
        => new("n", VaultwardenItemKind.Note, "f#k", username, uri, notes, "tok", seedOnly);

    /// <summary>Plans one item against one live item.</summary>
    public static (VaultwardenAction Action, string Attributes) Compare(VaultwardenItem item, VaultwardenCipher live, string value = "v")
    {
        var plan = VaultwardenPlanner.Plan([item], new Dictionary<string, string> { ["n"] = value }, [live]);
        var change = plan.Changes.ShouldHaveSingleItem();
        return (change.Action, string.Join("|", change.Attributes));
    }

    /// <summary>Encrypts a text under the key.</summary>
    public static string Encrypted(string text, BitwardenKey key) => BitwardenEncString.EncryptText(text, key);

    /// <summary>Lists the property names of an object, sorted and comma separated.</summary>
    public static string Names(JsonNode body) => string.Join(",", body.AsObject().Select(static pair => pair.Key).Order(StringComparer.Ordinal));

    /// <summary>Builds a client whose requests are answered by the function.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(RuleCategories.Reliability, RuleIds.CA2000, Justification = ClientDisposesHandler)]
    public static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond) => new(new DelegateHttpMessageHandler(respond));

    /// <summary>Builds a client whose requests are answered by the asynchronous function.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(RuleCategories.Reliability, RuleIds.CA2000, Justification = ClientDisposesHandler)]
    public static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) => new(new DelegateHttpMessageHandler(respond));

    /// <summary>Builds a JSON answer.</summary>
    public static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>Returns the standard declaration with one piece of text replaced.</summary>
    public static string With(string find, string replace) => VaultwardenFixture.Declaration.Replace(find, replace, StringComparison.Ordinal);

    /// <summary>Returns the standard declaration followed by a comment, so that the whole text is exactly that many ASCII bytes.</summary>
    public static string Padded(int bytes) => VaultwardenFixture.Declaration + "\n# " + new string('x', bytes - VaultwardenFixture.Declaration.Length - 4) + "\n";

    /// <summary>Gives every item of an organization-details answer a key of its own, as a current web client does, unless it has one.</summary>
    public static JsonNode? Rekey(JsonNode? body, BitwardenKey organization)
    {
        using var own = new BitwardenKey(Enumerable.Range(100, 64).Select(static i => (byte)i).ToArray());
        if (body?["data"] is JsonArray data)
        {
            foreach (var cipher in data.OfType<JsonObject>().Where(static cipher => !cipher.ContainsKey("key")))
            {
                var fields = Reencrypt(cipher, organization, own);
                foreach (var pair in fields.ToList())
                {
                    cipher[pair.Key] = pair.Value?.DeepClone();
                }

                cipher["key"] = BitwardenEncString.Encrypt(own.Bytes, organization);
            }
        }

        return body;
    }

    private static JsonObject Reencrypt(JsonObject source, BitwardenKey from, BitwardenKey to)
        => new(source.Select(pair => KeyValuePair.Create(pair.Key, Reencrypt(pair.Value, from, to))));

    private static JsonNode? Reencrypt(JsonNode? node, BitwardenKey from, BitwardenKey to)
        => node switch
        {
            JsonObject obj => Reencrypt(obj, from, to),
            JsonArray array => new JsonArray([.. array.Select(item => Reencrypt(item, from, to))]),
            JsonValue value when value.TryGetValue<string>(out var text) && text.StartsWith("2.", StringComparison.Ordinal) => JsonValue.Create(BitwardenEncString.EncryptText(BitwardenEncString.DecryptText(text, from), to)),
            null => null,
            _ => node.DeepClone()
        };
}
