using SharedKernel.Cryptography;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Signs in as the sync account, finds or creates the organization and the collection, and converges the declared items.</summary>
internal sealed class VaultwardenReconciliation(VaultwardenApi api, VaultwardenSite site, VaultwardenValues values, Func<bool> selfTest)
{
    private bool refused;

    /// <summary>Runs one verb and returns 1 when the server does not match the declaration after the verb.</summary>
    /// <param name="output">The destination of the lines.</param>
    /// <param name="verb"><c>plan</c>, <c>apply</c> or <c>verify</c>.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <exception cref="InvalidDataException">The server's answer cannot be used.</exception>
    public async Task<int> Execute(TextWriter output, string verb, CancellationToken ct)
    {
        var apply = verb == "apply";
        if (apply && !selfTest())
        {
            await Say(output, CryptographySelfTest.Failure, ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var session = await Open(output, apply, ct).ConfigureAwait(false);
        if (session is null)
        {
            return site.Register && verb == "plan" ? 0 : 1;
        }

        try
        {
            return await Converge(output, verb, session, ct).ConfigureAwait(false);
        }
        finally
        {
            session.Wipe();
        }
    }

    private async Task<int> Converge(TextWriter output, string verb, VaultwardenSession session, CancellationToken ct)
    {
        var apply = verb == "apply";
        var organization = await Organization(output, session, apply, ct).ConfigureAwait(false);
        if (organization is null)
        {
            return site.CreateOrganization && verb == "plan" && !refused ? 0 : 1;
        }

        try
        {
            return await Collection(output, verb, session.UserId, organization, ct).ConfigureAwait(false);
        }
        finally
        {
            organization.Wipe();
        }
    }

    private async Task<int> Collection(TextWriter output, string verb, string userId, VaultwardenOrganization organization, CancellationToken ct)
    {
        var apply = verb == "apply";
        var collection = await VaultwardenCollections.Find(api, organization, site.Collection, ct).ConfigureAwait(false);
        if (collection is null && apply)
        {
            collection = await VaultwardenCollections.Create(api, organization, site.Collection, ct).ConfigureAwait(false);
            await Say(output, $"CONVERGED collection '{site.Collection}' created", ct).ConfigureAwait(false);
        }
        else if (collection is null)
        {
            await Say(output, $"PENDING collection '{site.Collection}': create", ct).ConfigureAwait(false);
        }
        else
        {
            await Say(output, $"OK collection '{site.Collection}'", ct).ConfigureAwait(false);
        }

        var pending = await Items(output, userId, organization, collection, apply, ct).ConfigureAwait(false);
        return pending && verb != "plan" ? 1 : 0;
    }

    private async Task<bool> Items(TextWriter output, string userId, VaultwardenOrganization organization, string? collection, bool apply, CancellationToken ct)
    {
        var plan = await Plan(organization, collection, ct).ConfigureAwait(false);
        try
        {
            var pending = await VaultwardenReport.Write(output, plan).ConfigureAwait(false);
            if (!apply || collection is null || !pending)
            {
                return pending || collection is null;
            }

            await VaultwardenItems.Write(api, organization, userId, collection, plan, values.Items, ct).ConfigureAwait(false);
        }
        finally
        {
            plan.Wipe();
        }

        var again = await Plan(organization, collection, ct).ConfigureAwait(false);
        var remaining = again.Changes.Count(static change => change.Action != VaultwardenAction.Unchanged);
        again.Wipe();
        await Say(output, remaining == 0 ? "CONVERGED every declared item matches after a fresh read" : $"FAILED {remaining} declared item(s) still differ after a fresh read", ct).ConfigureAwait(false);
        return remaining != 0;
    }

    private async Task<VaultwardenPlan> Plan(VaultwardenOrganization organization, string? collection, CancellationToken ct)
    {
        var live = await VaultwardenItems.Read(api, organization, collection, ct).ConfigureAwait(false);
        try
        {
            return VaultwardenPlanner.Plan(site.Items, values.Items, live);
        }
        catch (InvalidDataException)
        {
            live.ForEach(static cipher => cipher.Wipe());
            throw;
        }
    }

    private async Task<VaultwardenSession?> Open(TextWriter output, bool apply, CancellationToken ct)
    {
        // WHY: a server answers for an address it does not know with settings of its own invention, so any shape-valid announcement that differs from the declaration only means "not this account's".
        // The settings are never used to derive anything: a derived value is sent only under the declared settings, which were validated when the declaration was read.
        var announced = await api.Prelogin(site.Email, ct).ConfigureAwait(false);
        var matches = announced == site.Kdf;
        var session = matches ? await VaultwardenSignIn.Open(api, site.Email, values.Password, site.Kdf, ct).ConfigureAwait(false) : null;
        if (session is not null)
        {
            return session;
        }

        if (!(apply && site.Register))
        {
            await Say(output, (matches, site.Register) switch
            {
                (true, true) => "PENDING account: sign-in was refused; apply registers the account when it does not exist and stops when it does",
                (true, false) => "FAILED the server refused the sync account's credential",
                (false, true) => "PENDING account: the server announces other key derivation settings than declared; apply registers the account when it does not exist and stops when it does",
                _ => "FAILED the server announces other key derivation settings than declared; nothing derived from the master password was sent"
            }, ct).ConfigureAwait(false);
            return null;
        }

        var payload = VaultwardenRegistration.Payload(site.Email, site.Name, values.Password, site.Kdf);
        if (!await VaultwardenRegistration.Register(api, payload, ct).ConfigureAwait(false))
        {
            await Say(output, "FAILED sign-in was refused and the server declined to register the account: the address is taken with another master password, or registration is closed; not retried", ct).ConfigureAwait(false);
            return null;
        }

        await Say(output, "CONVERGED account registered", ct).ConfigureAwait(false);
        var created = await VaultwardenSignIn.Open(api, site.Email, values.Password, site.Kdf, ct).ConfigureAwait(false);
        if (created is null)
        {
            await Say(output, "FAILED the server refused the new account's credential", ct).ConfigureAwait(false);
        }

        return created;
    }

    private string? Refusal(VaultwardenOrganization organization) => organization.Role switch
    {
        0 when !site.CreateOrganization => $"the sync account is an owner of organization '{site.Organization}', which is more than sync needs; use a manager with access to all collections, then run again",
        1 => $"the sync account is an administrator of organization '{site.Organization}', which is more than sync needs; use a manager with access to all collections, then run again",
        2 => $"the sync account is an ordinary user of organization '{site.Organization}', which cannot read or write the organization's items; use a manager with access to all collections, then run again",
        3 or 4 when !organization.EditAnyCollection => $"the sync account is not allowed to edit any collection of organization '{site.Organization}'; use a manager with access to all collections, then run again",
        _ => null,
    };

    private async Task<VaultwardenOrganization?> Organization(TextWriter output, VaultwardenSession session, bool apply, CancellationToken ct)
    {
        var organization = await VaultwardenOrganizations.Find(api, session, site.Organization, ct).ConfigureAwait(false);
        if (organization is not null && Refusal(organization) is { } refusal)
        {
            organization.Wipe();
            await Say(output, $"FAILED {refusal}", ct).ConfigureAwait(false);
            refused = true;
            return null;
        }

        if (organization is not null)
        {
            await Say(output, $"OK organization '{site.Organization}'", ct).ConfigureAwait(false);
            return organization;
        }

        if (apply && site.CreateOrganization)
        {
            organization = await VaultwardenOrganizations.Create(api, session, site.Email, site.Organization, site.Collection, ct).ConfigureAwait(false);
            await Say(output, $"CONVERGED organization '{site.Organization}' created", ct).ConfigureAwait(false);
            return organization;
        }

        await Say(output, site.CreateOrganization
            ? $"PENDING organization '{site.Organization}': create"
            : $"FAILED the sync account is not a member of organization '{site.Organization}'; invite it as a manager with access to all collections and confirm it, then run again", ct).ConfigureAwait(false);
        return null;
    }

    private static async Task Say(TextWriter output, string text, CancellationToken ct) => await output.WriteLineAsync(text.AsMemory(), ct).ConfigureAwait(false);
}
