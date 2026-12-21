namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the live users and the live groups that the people commands compare with a declaration.</summary>
internal static class AuthentikDirectory
{
    /// <summary>Reads every user.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape.</exception>
    public static async Task<IReadOnlyList<AuthentikAccount>> Users(AuthentikApi api, CancellationToken ct)
    {
        var users = await api.List("core/users/", ct).ConfigureAwait(false);
        return [.. users.Select(AuthentikAccount.From)];
    }

    /// <summary>Reads every group, as its name and the identifier that the membership calls need.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused a request.</exception>
    /// <exception cref="InvalidDataException">A listing is not in the documented shape.</exception>
    public static async Task<IReadOnlyDictionary<string, string>> Groups(AuthentikApi api, CancellationToken ct)
    {
        var groups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in await api.List("core/groups/?include_users=false", ct).ConfigureAwait(false))
        {
            if (AuthentikApi.Text(group, "name") is { } name && AuthentikApi.Text(group, "pk") is { } pk)
            {
                groups[name] = pk;
            }
        }

        return groups;
    }
}
