using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Gets a set-password link to each person who has none yet: by email when Authentik can, otherwise into an owner-only file.</summary>
internal static class AuthentikPasswordLinks
{
    /// <summary>Delivers the links, and returns <see langword="false"/> when a link could not be minted. A link is never printed.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">Authentik answered outside its documented shape.</exception>
    /// <exception cref="IOException">The links file cannot be written.</exception>
    public static async Task<bool> Deliver(InvocationConfiguration io, AuthentikApi api, IReadOnlyList<string> usernames, IReadOnlyDictionary<string, long> created, AuthentikPeopleDeclaration declaration, string? file, CancellationToken ct)
    {
        if (usernames.Count == 0)
        {
            return true;
        }

        var users = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var live = users.ToDictionary(static account => account.Username, static account => account.Pk, StringComparer.Ordinal);
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var username in usernames.Distinct(StringComparer.Ordinal))
        {
            var pk = created.TryGetValue(username, out var key) ? key : live[username];
            if (await AuthentikRecovery.Email(api, pk, ct).ConfigureAwait(false))
            {
                await io.Output.WriteLineAsync($"OK {username}: Authentik emailed the set-password link".AsMemory(), ct).ConfigureAwait(false);
            }
            else if (await AuthentikRecovery.Mint(api, pk, ct).ConfigureAwait(false) is { } link)
            {
                links[username] = link;
            }
            else
            {
                await io.Error.WriteLineAsync($"FAIL {username}: no set-password link, Authentik would not mint one (does the active brand have a recovery flow?)".AsMemory(), ct).ConfigureAwait(false);
                return false;
            }
        }

        return links.Count == 0 || await Write(io, file!, links, declaration, ct).ConfigureAwait(false);
    }

    /// <summary>Writes minted links for delivery out of band. Returns <see langword="false"/> when the file cannot be written.</summary>
    public static async Task<bool> Write(InvocationConfiguration io, string file, IReadOnlyDictionary<string, string> links, AuthentikPeopleDeclaration declaration, CancellationToken ct)
    {
        try
        {
            AuthentikRecovery.WriteCards(file, links, declaration.Handoff, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            await io.Error.WriteLineAsync("FAIL the links file could not be written; the minted links were discarded".AsMemory(), ct).ConfigureAwait(false);
            return false;
        }

        await io.Output.WriteLineAsync($"OK minted {links.Count} set-password link(s) into the links file, readable only by its owner. Hand them over out of band, then delete the file. A link opened twice is spent: mint another with `people links`.".AsMemory(), ct).ConfigureAwait(false);
        return true;
    }
}
