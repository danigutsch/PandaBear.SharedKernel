using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Deletes every app token that an account holds, authenticated as that account, and proves the sweep.</summary>
/// <remarks>
/// OpenCloud lists and deletes only the tokens of the account that authenticates, and ignores the account that a request names. The sweep therefore
/// signs in as the account with a short-lived token minted for it, deletes the others by identifier, checks that only its own token remains, deletes that
/// one last and then shows that it no longer authenticates.
/// </remarks>
/// <param name="api">The app-token service client.</param>
/// <param name="dav">Sends a WebDAV request with a credential and reports whether the answer is the given status.</param>
internal sealed class OpenCloudSweep(OpenCloudAppTokenApi api, Func<AuthenticationHeaderValue, HttpStatusCode, CancellationToken, Task<bool>> dav)
{
    /// <summary>Deletes the account's tokens and returns the identifiers removed, and the failure when the sweep is not complete and proven.</summary>
    internal async Task<OpenCloudSweepResult> Run(OpenCloudMinted own, string user, CancellationToken ct)
    {
        var header = OpenCloudCredentials.Basic(user, own.Token);
        var listed = await api.List(header, ct).ConfigureAwait(false);
        var mine = listed.Where(entry => entry.Created == own.Created && entry.Expiration == own.Expiration && own.Created.Length > 0).ToArray();
        if (mine.Length != 1)
        {
            return new("The sweep could not tell its own token from the account's tokens, so nothing was deleted.", []);
        }

        var others = listed.Where(entry => entry != mine[0]).ToArray();
        var removed = new List<string>();
        foreach (var entry in others)
        {
            try
            {
                await api.Delete(header, entry.Id, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
            {
                return new($"Deleting {entry.Id} failed and {others.Length - removed.Count} of {others.Length} token(s) remain: the sweep is INCOMPLETE.", removed);
            }

            removed.Add(entry.Id);
        }

        var remaining = await api.List(header, ct).ConfigureAwait(false);
        if (remaining.Count != 1 || remaining[0] != mine[0])
        {
            return new($"The account still holds {remaining.Count - 1} other token(s) after the sweep: the sweep is INCOMPLETE.", removed);
        }

        await api.Delete(header, mine[0].Id, ct).ConfigureAwait(false);
        return new(await dav(header, HttpStatusCode.Unauthorized, ct).ConfigureAwait(false) ? null : "The sweep's own token still authenticates after its deletion.", removed);
    }
}
