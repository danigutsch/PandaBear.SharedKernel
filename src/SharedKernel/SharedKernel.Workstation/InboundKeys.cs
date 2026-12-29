using System.Globalization;
using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>The public keys that may log in to the account on one device.</summary>
public sealed class InboundKeys
{
    private const int MaxKeys = 128;

    /// <summary>Gets the name of the device, which must be the one that the caller selected, so that no device gets the keys of another one.</summary>
    public required string Device { get; init; }

    /// <summary>
    /// Gets the entries, 1 to 128 distinct ed25519 public keys, each as <c>ssh-ed25519 &lt;Base64&gt; &lt;comment&gt;</c> with an optional comment
    /// and without login options.
    /// </summary>
    public required IReadOnlyList<string> AuthorizedKeys { get; init; }

    /// <summary>Gets why the keys are invalid, or <see langword="null"/>. The problem names an index and never quotes an entry.</summary>
    internal string? Problem
    {
        get
        {
            if (!DeclarationRules.IsName(Device ?? string.Empty, "_-"))
            {
                return "device must be a name made of letters, digits, _, and -.";
            }

            if (AuthorizedKeys is not { Count: > 0 and <= MaxKeys })
            {
                return "authorizedKeys must have 1 to 128 entries.";
            }

            HashSet<string> keys = new(StringComparer.Ordinal);
            for (var index = 0; index < AuthorizedKeys.Count; index++)
            {
                if (Key(AuthorizedKeys[index]) is not { } key || !keys.Add(key))
                {
                    return string.Create(CultureInfo.InvariantCulture, $"authorizedKeys[{index}] must be a distinct ed25519 public key without login options.");
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Reads the keys from <c>{ "version": 1, "device": "...", "authorizedKeys": [ ... ] }</c>. The format is strict: an unknown or repeated
    /// property is an error.
    /// </summary>
    /// <param name="json">The UTF-8 document.</param>
    /// <returns>The validated keys.</returns>
    /// <exception cref="InvalidOperationException">The document is not valid. The message never quotes it.</exception>
    public static InboundKeys ParseDocument(ReadOnlySpan<byte> json)
    {
        var document = ProtectedDocument.Parse(json, "authorized keys", WorkstationJsonContext.Default.InboundKeysDocument, static document => document.Version);
        InboundKeys keys = new() { Device = document.Device, AuthorizedKeys = document.AuthorizedKeys };
        return keys.Problem is { } problem ? throw new InvalidOperationException(problem) : keys;
    }

    /// <summary>
    /// Reports whether a member of a JSON object has the same public keys as <see cref="AuthorizedKeys"/>, compared as sets. The type and the key
    /// count; the order, a repetition, and the comment after a key do not.
    /// </summary>
    /// <param name="json">The UTF-8 text of a JSON object without a repeated member. The caller clears it; the copy that is read is cleared here.</param>
    /// <param name="member">
    /// The name of the top-level member, whose value is one text with one key or a list of such texts. It is a name and no path, so a <c>.</c> in it
    /// has no meaning. A key can have another type than the entries here, and then differs from all of them.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="member"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// These keys are not valid, or the text is no such object, has no such member, or an entry is no plain public key. An entry with login
    /// options, such as <c>from=</c> or <c>command=</c>, is refused, because those change what the key may do. The message never quotes the text.
    /// </exception>
    public bool HasSameKeys(ReadOnlySpan<byte> json, string member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (Problem is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        using var document = PrivateDocument.Parse(json, "The document");
        return Offered(document.Root, member).SetEquals(AuthorizedKeys.Select(Key)!);
    }

    private static string? Key(string? line) =>
        line is not null && line.StartsWith(SshText.Ed25519 + " ", StringComparison.Ordinal) ? SshText.EntryKey(line) : null;

    /// <summary>Returns the keys of the member, each as its Base64 text, which repeats the type.</summary>
    private static HashSet<string> Offered(JsonElement document, string member)
    {
        if (!document.TryGetProperty(member, out var value))
        {
            throw new InvalidOperationException($"The document has no member {member}.");
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => [Offered(value) ?? throw Refused(member)],
            JsonValueKind.Array =>
            [
                .. value.EnumerateArray().Select((entry, index) =>
                    Offered(entry) ?? throw Refused(string.Create(CultureInfo.InvariantCulture, $"{member}[{index}]"))),
            ],
            _ => throw new InvalidOperationException($"The member {member} must be a text with one public key or a list of such texts."),
        };
    }

    private static string? Offered(JsonElement entry) => entry.ValueKind == JsonValueKind.String ? SshText.EntryKey(entry.GetString()) : null;

    private static InvalidOperationException Refused(string name) =>
        new($"The member {name} must be a public key on one line without login options.");
}
