using System.Text;
using SharedKernel.CodeAnalysis;
using SharedKernel.IO;
using SharedKernel.Secrets;

namespace SharedKernel.Custody;

/// <summary>
/// The credentials of one command run: a name that the environment sets keeps its value, and any other mapped name is taken from its source the first time a
/// command asks for it. A name that no command asks for is never read, and a name that the map does not hold is read from the environment only.
/// </summary>
[RuleExemption(RuleIds.SKSTYLE036, "A command reads a credential where it reads an environment variable, which is synchronous code, so the store is read on the thread that asks.")]
public sealed class SiteCustody
{
    private const int MaxDocument = 1_048_576;

    private static readonly AsyncLocal<SiteCustody?> Active = new();

    private readonly CredentialMap map;
    private readonly SiteStore store;
    private readonly CancellationToken token;
    private readonly Dictionary<string, string?> resolved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> documents = new(StringComparer.Ordinal);

    /// <summary>Creates the custody of one run.</summary>
    /// <param name="map">Where each mapped name takes its value from.</param>
    /// <param name="store">Reads the encrypted files.</param>
    /// <param name="token">Cancels a read.</param>
    internal SiteCustody(CredentialMap map, SiteStore store, CancellationToken token)
    {
        this.map = map;
        this.store = store;
        this.token = token;
    }

    /// <summary>Gets the store of the active run, or <see langword="null"/> when the run has none.</summary>
    public static SiteStore? ActiveStore => Active.Value?.store;

    /// <summary>Reads a credential: the environment variable of that name when it is set, otherwise the mapped source, otherwise nothing.</summary>
    /// <exception cref="CustodyRefusalException">The source holds no value for a required name, or exists but cannot be read.</exception>
    public static string? Read(string name)
    {
        var environment = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrEmpty(environment) ? environment : Active.Value?.Resolve(name) ?? environment;
    }

    /// <summary>Makes this custody the one that <see cref="Read"/> uses until the scope is disposed.</summary>
    internal IDisposable Enter()
    {
        var previous = Active.Value;
        Active.Value = this;
        return new Scope(previous);
    }

    /// <summary>Reads one key of an encrypted file of the site store, once per run: a roster, as YAML.</summary>
    /// <exception cref="CustodyRefusalException">The run has no store, or the file or key cannot be read.</exception>
    public static string ReadEncrypted(SecretRef reference)
    {
        var custody = Active.Value ?? throw new CustodyRefusalException("A roster needs --credentials, whose directory is the site store.");
        var key = "secret:" + reference;
        if (!custody.documents.TryGetValue(key, out var text))
        {
            try
            {
                text = custody.store.Read(reference, null, custody.token).GetAwaiter().GetResult()
                    ?? throw new CustodyRefusalException("A roster's encrypted file or key does not exist.");
            }
            catch (CustodyRefusalException refusal)
            {
                throw new CustodyRefusalException("The roster " + reference + ": " + refusal.Message);
            }

            custody.documents[key] = text;
        }

        return text;
    }

    /// <summary>Reads a plain file of the site store.</summary>
    /// <exception cref="CustodyRefusalException">The run has no store, or the file is outside it, missing or too large.</exception>
    public static string ReadPlain(string path)
    {
        var custody = Active.Value ?? throw new CustodyRefusalException("A roster needs --credentials, whose directory is the site store.");
        if (!RepositoryPath.TryParse(path, out var relative))
        {
            throw new CustodyRefusalException("A roster file is a relative path inside the site store.");
        }

        try
        {
            var bytes = BoundedReader.ReadFile(relative.ResolveUnder(custody.store.Root), MaxDocument, custody.token).GetAwaiter().GetResult();
            return bytes is null ? throw new CustodyRefusalException("A roster file is larger than 1 MiB.") : new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or InvalidOperationException)
        {
            throw new CustodyRefusalException("A roster file cannot be read.", exception);
        }
    }

    private string? Resolve(string name)
    {
        if (!map.Sources.TryGetValue(name, out var source) && !TryPattern(name, out source))
        {
            return null;
        }

        if (!resolved.TryGetValue(name, out var value))
        {
            value = ReadSource(name, source);
            resolved[name] = value;
        }

        return value ?? (source.Optional ? null : throw new CustodyRefusalException($"Credential {name} has no value in its source."));
    }

    private bool TryPattern(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CredentialSource? source)
    {
        source = null;
        var prefix = map.Patterns?.Keys.Where(candidate => name.Length > candidate.Length && name.StartsWith(candidate, StringComparison.Ordinal)).OrderByDescending(static candidate => candidate.Length).FirstOrDefault();
        if (prefix is null)
        {
            return false;
        }

        var pattern = map.Patterns![prefix];
        var rest = name[prefix.Length..];
        var reference = SecretRef.Create(pattern.Secret.Replace("{name}", rest, StringComparison.Ordinal));
        if (!rest.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') || reference.IsFailure)
        {
            throw new CustodyRefusalException($"Credential {name}: the name does not make a valid encrypted key.");
        }

        source = new CredentialSource(null, reference.Value, pattern.Revision, pattern.Optional);
        return true;
    }

    private string? ReadSource(string name, CredentialSource source)
    {
        string? text;
        try
        {
            text = source.Secret is { } reference
                ? store.Read(reference, source.Revision, token).GetAwaiter().GetResult()
                : Environment.GetEnvironmentVariable(source.Environment!);
        }
        catch (CustodyRefusalException refusal)
        {
            throw new CustodyRefusalException($"Credential {name}: {refusal.Message}");
        }

        return text?.Contains('\0', StringComparison.Ordinal) == true ? throw new CustodyRefusalException($"Credential {name} holds a value that cannot be used.")
            : string.IsNullOrEmpty(text) ? null : text;
    }

    private sealed class Scope(SiteCustody? previous) : IDisposable
    {
        public void Dispose() => Active.Value = previous;
    }
}
