namespace SharedKernel.Inventory.Tool;

/// <summary>The sequence that decides, changes and proves one administrator password.</summary>
/// <param name="api">Login and change calls for the administrator.</param>
/// <param name="desired">The password the server must end with.</param>
/// <param name="candidates">The values the server may still hold, in order of preference.</param>
internal sealed class AdminPasswordChange(AdminPasswordApi api, string desired, IReadOnlyList<string> candidates)
{
    /// <summary>Runs the sequence and returns the exit code with a message that names no password.</summary>
    /// <param name="change">Whether the password may be changed; otherwise only the desired value is tried.</param>
    /// <param name="ct">Cancellation.</param>
    internal async Task<(int Code, string Message)> Run(bool change, CancellationToken ct)
    {
        if (await Accepted(desired, ct).ConfigureAwait(false))
        {
            return (0, change ? "OK The desired password already authenticates; nothing was changed." : "OK The desired password authenticates.");
        }

        if (!change)
        {
            return (1, "FAIL The desired password does not authenticate.");
        }

        string? token = null;
        string? current = null;
        foreach (var candidate in candidates)
        {
            token = await api.Login(candidate, ct).ConfigureAwait(false);
            if (token is not null)
            {
                current = candidate;
                break;
            }
        }

        if (token is null || current is null)
        {
            return (2, "REFUSED Neither the desired nor a previous password authenticates, so the live credential is unknown. Nothing was changed and no further value was tried.");
        }

        await api.Change(token, current, desired, ct).ConfigureAwait(false);
        await Close(token).ConfigureAwait(false);
        if (!await Accepted(desired, ct).ConfigureAwait(false))
        {
            return (1, "FAIL The server accepted the change but the desired password does not log in.");
        }

        return await Accepted(current, ct).ConfigureAwait(false)
            ? (1, "FAIL The replaced password still authenticates after the change.")
            : (0, "OK The password was changed; the desired value logs in and the replaced value no longer does.");
    }

    private async Task<bool> Accepted(string password, CancellationToken ct)
    {
        var token = await api.Login(password, ct).ConfigureAwait(false);
        if (token is not null)
        {
            await Close(token).ConfigureAwait(false);
        }

        return token is not null;
    }

    // A session that was opened with the replaced password may already be gone, so a failed logout is not a failed change.
    private async Task Close(string token)
    {
        try
        {
            await api.Logout(token, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, CancellationToken.None))
        {
            // The session expires on its own; the change has already been decided.
        }
    }
}
