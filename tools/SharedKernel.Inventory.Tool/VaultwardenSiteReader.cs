using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Cryptography;
using SharedKernel.IO;
using SharedKernel.Secrets;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the versioned vault declaration with exact keys. The master password is an environment variable name or an encrypted-store reference, and every item value is an encrypted-store reference.</summary>
internal static class VaultwardenSiteReader
{
    private const string DefaultDevice = "sharedkernel-vault-sync";

    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<VaultwardenSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw Invalid("The declaration is larger than 256 KiB.");
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes)), ["version", "endpoint", "account", "organization", "collection", "items"], ["deviceId"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw Invalid("Only version 1 is supported.");
        }

        var account = Fields(root["account"], ["email", "name", "kdf"], ["passwordRef", "passwordSecret", "register", "maxMemoryMiB"]);
        var organization = Fields(root["organization"], ["name"], ["create"]);
        var (variable, secret) = Password(account);
        var maximum = account.TryGetValue("maxMemoryMiB", out var ceiling) ? Count(ceiling, 1024) : 1024;
        var kdf = ReadKdf(account["kdf"], maximum);
        var items = ItemNodes(root["items"]);
        return new VaultwardenSite(Origin(Text(root["endpoint"])), root.TryGetValue("deviceId", out var device) ? Device(device) : DefaultDevice, Email(account["email"]), Text(account["name"]),
            variable, secret, kdf, maximum, account.TryGetValue("register", out var register) && Flag(register), Text(organization["name"]),
            organization.TryGetValue("create", out var create) && Flag(create), Text(root["collection"]), ReadItems(items));
    }

    /// <summary>Reads an environment variable name and refuses a value that looks like the secret itself.</summary>
    /// <exception cref="FormatException">The value is not a plausible variable name.</exception>
    internal static string Reference(YamlValue value)
        => Text(value) is { Length: <= 128 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_') && !char.IsAsciiDigit(name[0])
            ? name : throw Invalid("A password reference must name an environment variable, not hold a password.");

    /// <summary>Creates the error for a declaration that is not accepted.</summary>
    internal static FormatException Invalid(string message) => new(message);

    private static (string? Variable, string? Secret) Password(Dictionary<string, YamlValue> account)
    {
        var hasVariable = account.TryGetValue("passwordRef", out var variable);
        var hasSecret = account.TryGetValue("passwordSecret", out var secret);
        if (hasVariable == hasSecret)
        {
            throw Invalid("Declare the master password as exactly one of passwordRef (an environment variable) and passwordSecret (an encrypted-store reference).");
        }

        return hasVariable ? (Reference(variable!), null) : (null, SecretReference(secret!));
    }

    private static string SecretReference(YamlValue value)
        => SecretRef.Create(Text(value)).IsSuccess ? Text(value) : throw Invalid("A secret reference must be '<file>#<key path>' inside the encrypted store.");

    private static BitwardenKdf ReadKdf(YamlValue node, int maximumMemory)
    {
        var fields = Fields(node, ["type"], ["iterations", "memoryMiB", "parallelism"]);
        var kdf = Text(fields["type"]) switch
        {
            "pbkdf2" => new BitwardenKdf(false, fields.TryGetValue("iterations", out var rounds) ? Count(rounds, 10_000_000) : 600_000, 0, 0),
            "argon2id" => new BitwardenKdf(true, Count(Required(fields, "iterations"), 100), Count(Required(fields, "memoryMiB"), 1024), Count(Required(fields, "parallelism"), 64)),
            _ => throw Invalid("kdf.type must be pbkdf2 or argon2id.")
        };
        try
        {
            kdf.Validate(maximumMemory);
        }
        catch (InvalidDataException ex)
        {
            throw Invalid(ex.Message);
        }

        return kdf;
    }

    private static YamlValue Required(Dictionary<string, YamlValue> fields, string name)
        => fields.TryGetValue(name, out var value) ? value : throw Invalid($"kdf.{name} is required for argon2id.");

    private static IReadOnlyList<YamlValue> ItemNodes(YamlValue node)
        => Items(node) is { Count: > 0 and <= 500 } list ? list : throw Invalid("Declare between 1 and 500 items.");

    private static List<VaultwardenItem> ReadItems(IReadOnlyList<YamlValue> nodes)
    {
        var items = new List<VaultwardenItem>();
        foreach (var node in nodes)
        {
            var fields = Fields(node, ["name", "secret"], ["kind", "username", "uri", "notes", "field", "seedOnly"]);
            var kind = fields.TryGetValue("kind", out var declared) ? Kind(declared) : VaultwardenItemKind.Login;
            if (kind == VaultwardenItemKind.Note && fields.ContainsKey("username"))
            {
                throw Invalid("A note item has no user name; its value lives in the hidden field.");
            }

            if (kind == VaultwardenItemKind.Login && fields.ContainsKey("field"))
            {
                throw Invalid("Only a note item names a hidden field.");
            }

            items.Add(new VaultwardenItem(Name(fields["name"]), kind, SecretReference(fields["secret"]), Optional(fields, "username", 256), ItemUri(Optional(fields, "uri", 2048)), Optional(fields, "notes", 10_000),
                kind == VaultwardenItemKind.Note ? Optional(fields, "field", 128) ?? "token" : null, fields.TryGetValue("seedOnly", out var seed) && Flag(seed)));
        }

        if (items.Select(static item => item.Name).Distinct(StringComparer.Ordinal).Count() != items.Count)
        {
            throw Invalid("Every item needs a different name.");
        }

        if (items.Select(static item => item.Secret).Distinct(StringComparer.Ordinal).Count() != items.Count)
        {
            throw Invalid("Every item must name a different encrypted value.");
        }

        return items;
    }

    private static string Name(YamlValue value)
        => Text(value) is { Length: <= 256 } name && name == name.Trim() ? name : throw Invalid("An item name is invalid.");

    private static string? Optional(Dictionary<string, YamlValue> fields, string name, int maximum)
        => fields.TryGetValue(name, out var value) ? Text(value) is { } text && text.Length <= maximum ? text : throw Invalid($"{name} is too long.") : null;

    private static VaultwardenItemKind Kind(YamlValue value)
        => Text(value) switch
        {
            "login" => VaultwardenItemKind.Login,
            "note" => VaultwardenItemKind.Note,
            _ => throw Invalid("kind must be login or note.")
        };

    // Bitwarden lowercases the address with full Unicode case mapping before it derives the key; only an ASCII address is certain to derive the same key here.
    private static string Email(YamlValue value)
        => Text(value) is { Length: > 0 } email && email.All(static c => c is > ' ' and < '\u007f') ? email : throw Invalid("account.email must be a non-empty ASCII address without spaces; another character could derive a key that other clients cannot reproduce.");

    // An address is stored and shown in plain view, so it may carry no credential and must be a web address.
    private static string? ItemUri(string? value)
        => value is null || (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.UserInfo.Length == 0 && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            ? value : throw Invalid("uri must be an absolute http or https address without a user name or password.");

    private static string Device(YamlValue value)
        => Text(value) is { Length: <= 64 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? name : throw Invalid("deviceId may hold only letters, digits, hyphen, underscore and dot.");

    // A credential sent over plain HTTP is readable by the network, so only a loopback address may skip TLS.
    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri : throw Invalid("endpoint must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");
}
