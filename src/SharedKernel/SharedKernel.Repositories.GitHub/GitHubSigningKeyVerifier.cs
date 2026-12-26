using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.GitHub;

/// <summary>
/// Verifies that a GitHub account lists an SSH key as a signing key. That alone does not make a commit verified: its committer
/// address must also be a <see href="https://docs.github.com/en/authentication/managing-commit-signature-verification/about-commit-signature-verification">verified
/// address of the account</see>, which this check cannot see.
/// </summary>
public static partial class GitHubSigningKeyVerifier
{
    private const int PageSize = 100;
    private const int MaxPages = 10;
    private const int MaxResponseBytes = 1024 * 1024;
    private const int MaxKeyBytes = 16 * 1024;

    /// <summary>
    /// Compares the type and key of a public key file with the
    /// <see href="https://docs.github.com/en/rest/users/ssh-signing-keys">public list of signing keys</see> of an account.
    /// The comment of the key and its title on GitHub do not count. The list needs no token.
    /// </summary>
    /// <param name="client">A caller-owned client with the GitHub headers that refuses redirects.</param>
    /// <param name="account">The GitHub account.</param>
    /// <param name="publicKeyPath">The path of the OpenSSH public key file, which holds one key on one line.</param>
    /// <param name="output">Receives the answer.</param>
    /// <param name="error">Receives why there is no answer.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>0 when the account lists the key, 1 when it does not, and 2 when an input is invalid or GitHub gave no complete answer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Run(
        HttpClient client, string account, string publicKeyPath, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(publicKeyPath);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await SigningRefusal.Report(error, async () =>
        {
            if (!AccountName().IsMatch(account))
            {
                throw new ArgumentException("The GitHub account must be a name of letters, digits and hyphens.");
            }

            var bytes = await BoundedReader.ReadFile(publicKeyPath, MaxKeyBytes, cancellationToken).ConfigureAwait(false);
            var key = ParseFile(bytes ?? [])
                ?? throw new InvalidDataException("The file is not one OpenSSH public key.");
            var isListed = await IsListed(client, account, key, cancellationToken).ConfigureAwait(false);
            var answer = isListed
                ? $"GitHub lists the signing key for {account}. A commit shows as verified only when its committer address is also a verified address of that account."
                : $"GitHub does not list the signing key for {account}. Add the public key as a signing key in the settings of the account.";
            await output.WriteLineAsync(answer.AsMemory(), cancellationToken).ConfigureAwait(false);
            return isListed ? ToolExitCodes.Success : ToolExitCodes.Failed;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> IsListed(HttpClient client, string account, (string Type, string Key) key, CancellationToken cancellationToken)
    {
        for (var page = 1; page <= MaxPages; page++)
        {
            var uri = new Uri(string.Create(CultureInfo.InvariantCulture, $"https://api.github.com/users/{account}/ssh_signing_keys?per_page={PageSize}&page={page}"));
            var keys = await ReadPage(client, uri, cancellationToken).ConfigureAwait(false);
            if (keys.Contains(key))
            {
                return true;
            }

            if (keys.Count < PageSize)
            {
                return false;
            }
        }

        throw new InvalidOperationException("The account has more signing keys than the check reads.");
    }

    private static async Task<List<(string Type, string Key)>> ReadPage(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(GitHubRequestTimeout.Duration);
        try
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"GitHub answered the signing key request with HTTP {(int)response.StatusCode}."));
            }

            var body = await BoundedHttpContentReader.Read(
                response.Content, MaxResponseBytes, "The signing key answer of GitHub exceeds the size limit.", timeout.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return ReadKeys(document.RootElement);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw GitHubRequestTimeout.Create("signing key request");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("The signing key request to GitHub failed.");
        }
        catch (JsonException)
        {
            throw Malformed();
        }
    }

    private static List<(string Type, string Key)> ReadKeys(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Array)
        {
            throw Malformed();
        }

        List<(string Type, string Key)> keys = [];
        foreach (var entry in answer.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("key", out var key)
                || key.ValueKind != JsonValueKind.String || Parse(key.GetString()) is not { } parsed)
            {
                throw Malformed();
            }

            keys.Add(parsed);
        }

        return keys;
    }

    private static InvalidDataException Malformed() => new("GitHub returned an invalid list of signing keys.");

    private static (string Type, string Key)? ParseFile(byte[] content)
    {
        var lines = Encoding.UTF8.GetString(content).Split('\n').Where(static line => !string.IsNullOrWhiteSpace(line)).ToArray();
        return lines is [var line] ? Parse(line) : null;
    }

    private static (string Type, string Key)? Parse(string? text)
    {
        var fields = (text ?? string.Empty).Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        return fields is [var type, var key, ..] && KeyType().IsMatch(type) ? (type, key) : null;
    }

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AccountName();

    [GeneratedRegex("^(?:ssh-|sk-|ecdsa-)[A-Za-z0-9@.-]+\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyType();
}
