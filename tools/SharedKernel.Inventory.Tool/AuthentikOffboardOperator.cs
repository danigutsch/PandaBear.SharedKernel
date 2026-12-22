using System.CommandLine;
using SharedKernel.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reaps one named person's access to Authentik, and nothing else. The account is disabled and every group is removed; it is never deleted, because its
/// key is what every audit event naming the person refers to, and a disabled account authenticates nothing, so every application behind Authentik closes
/// with it. Disabling comes first: stripping groups first and failing halfway would leave an active account with an arbitrary half of its access, while a
/// disabled account that still holds groups is inert and the next run finishes the strip. The command reaps access, never data. It is a dry run unless
/// <c>--ack</c> is given, and it refuses while the declaration still declares the person, because the next <c>people apply</c> would enable the account
/// again and the revoke would report done and quietly expire.
/// </summary>
internal static class AuthentikOffboardOperator
{
    /// <summary>Registers <c>offboard</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, AuthentikSession session)
    {
        var site = new SiteOption(AuthentikPeopleCommandLine.SiteDescription);
        var person = new Option<string>("--person") { Required = true, Description = "The username to offboard. Exactly one person, named explicitly." };
        var ack = new Option<bool>("--ack") { Description = "Disable the account and remove its groups. Without it nothing changes." };
        var command = new Command("offboard", "Report what belongs to one person and, with --ack, disable their Authentik account and remove its groups. Access only, never data; refuses while they are still declared.") { site, person, ack };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("people", static declared => declared.People is not null, AuthentikRole.Operator),
            async (api, declared, token) => await Offboard(args.InvocationConfiguration, api, declared.People!, args.GetRequiredValue(person), args.GetValue(ack), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static async Task<int> Offboard(InvocationConfiguration io, AuthentikApi api, AuthentikPeopleDeclaration declaration, string username, bool ack, CancellationToken ct)
    {
        var output = io.Output;
        var users = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var account = users.FirstOrDefault(user => user.Username == username);
        var plan = new AuthentikOffboardPlan(username, account, declaration.Members.Any(person => person.Username == username), account is not null && await OwnsToken(api, account.Pk, ct).ConfigureAwait(false));
        await AuthentikOffboardReport.Write(output, declaration, plan, ack, ct).ConfigureAwait(false);
        if (!ack)
        {
            return 0;
        }

        if (plan.Declared || plan.OwnsToken)
        {
            await output.WriteLineAsync((plan.Declared
                ? $"REFUSED {username} is still declared, refusing to revoke: the next people apply would enable the account again. Remove them from the declaration first, then run this again. Nothing was changed."
                : $"REFUSED {username} owns the API token in use, refusing to revoke: disabling it would cut this run off halfway. Run it with another administrator's token. Nothing was changed.").AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (account is null)
        {
            return 0;
        }

        return await Revoke(io, api, account, ct).ConfigureAwait(false);
    }

    private static async Task<int> Revoke(InvocationConfiguration io, AuthentikApi api, AuthentikAccount account, CancellationToken ct)
    {
        var output = io.Output;
        if (account.IsActive)
        {
            await api.Send(HttpMethod.Patch, $"core/users/{account.Pk}/", new JsonObject { ["is_active"] = false }, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {account.Username}: account disabled (not deleted, for the audit trail)".AsMemory(), ct).ConfigureAwait(false);
        }

        var groups = await AuthentikDirectory.Groups(api, ct).ConfigureAwait(false);
        foreach (var name in account.Groups.Order(StringComparer.Ordinal))
        {
            if (!groups.TryGetValue(name, out var pk))
            {
                await output.WriteLineAsync($"WARN {account.Username}: unknown group {name}, left in place".AsMemory(), ct).ConfigureAwait(false);
                continue;
            }

            await AuthentikPeopleWriter.Leave(api, pk, account.Pk, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {account.Username}: -{name}".AsMemory(), ct).ConfigureAwait(false);
        }

        var readback = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var after = readback.FirstOrDefault(user => user.Username == account.Username);
        var done = after is { IsActive: false, Groups.Count: 0 };
        var report = new SmokeReport(io, ct);
        await report.Add(done
            ? SmokeVerdict.Pass($"{account.Username}: read back, disabled with no group.\nRevoked what this command owns. The operator steps above are still open: until they are done, {account.Username} may still hold access in other services.")
            : SmokeVerdict.Fail($"{account.Username}: read back, the account is still active or still holds groups")).ConfigureAwait(false);
        return report.ExitCode;
    }

    private static async Task<bool> OwnsToken(AuthentikApi api, long pk, CancellationToken ct)
    {
        var me = await api.Get("core/users/me/", ct).ConfigureAwait(false);
        return me["user"] is JsonObject { } user && user["pk"] is JsonValue { } value && value.TryGetValue<long>(out var key) && key == pk;
    }
}
