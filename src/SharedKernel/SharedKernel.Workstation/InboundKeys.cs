using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The public keys that may log in to the account on one device.</summary>
public sealed class InboundKeys
{
    private const int MaxKeys = 128;
    private const int MaxLineLength = 4096;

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

    private static string? Key(string? line) =>
        line is { Length: > 0 and <= MaxLineLength }
        && !line.Any(char.IsControl)
        && line.Trim() == line
        && line.Split(' ', 3) is ["ssh-ed25519", var key, ..]
        && SshText.IsEd25519Key(key)
            ? key
            : null;
}
