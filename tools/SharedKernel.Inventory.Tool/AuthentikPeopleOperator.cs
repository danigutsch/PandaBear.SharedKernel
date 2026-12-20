using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans, applies and verifies the Authentik accounts of the declared people. Only the declared usernames are managed: an account is created without a
/// password, its name, address and active state are set to the declared values, and its groups converge exactly to the declared set. A password is
/// never set and an undeclared account is reported and never touched. A person who has not chosen a password gets a set-password link, by email when
/// Authentik can send it and otherwise in an owner-only file, never on the output. <c>apply</c> reads everything back and fails unless it matches.
/// </summary>
internal static class AuthentikPeopleOperator
{
    /// <summary>Registers <c>plan</c>, <c>apply</c> and <c>verify</c> under <paramref name="parent"/>.</summary>
    public static void AddCommands(Command parent, AuthentikSession session)
    {
        var links = new Option<string?>("--links-file") { Description = "Where apply writes set-password links that Authentik could not email, readable only by its owner. Required while a person still needs a password." };
        var mfa = new Option<bool>("--require-admin-mfa") { Description = "Fail while a member of the declared admin group has no confirmed second factor." };
        DeclaredStateCommand.Add(parent, AuthentikPeopleCommandLine.SiteDescription,
        [
            new("plan", "Read the live users and groups and report what apply would change. Never changes anything."),
            new("apply", "Create and update the declared accounts, converge their groups, deliver set-password links, then read back and require a match. Never deletes an account."),
            new("verify", "Read the live users and groups and exit 1 on any difference."),
        ], async (args, verb, site, ct) => await session.Run(args.InvocationConfiguration, site, ("people", static declared => declared.People is not null, AuthentikRole.Operator),
            async (api, declared, token) => await Execute(args.InvocationConfiguration, api, declared.People!, verb, verb == "apply" ? args.GetValue(links) : null, verb == "verify" && args.GetValue(mfa), token).ConfigureAwait(false), ct).ConfigureAwait(false),
            (verb, command) =>
            {
                if (verb == "apply")
                {
                    command.Options.Add(links);
                }

                if (verb == "verify")
                {
                    command.Options.Add(mfa);
                }
            });
    }

    private static async Task<int> Execute(InvocationConfiguration io, AuthentikApi api, AuthentikPeopleDeclaration declaration, string verb, string? linksFile, bool requireMfa, CancellationToken ct)
    {
        var output = io.Output;
        if (requireMfa && declaration.AdminGroup is null)
        {
            await output.WriteLineAsync("REFUSED --require-admin-mfa needs people.adminGroup in the declaration".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var live = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var groups = await AuthentikDirectory.Groups(api, ct).ConfigureAwait(false);
        var plan = AuthentikPeoplePlanner.Build(declaration, live);
        var missing = MissingGroups(declaration, groups);
        if (verb != "apply")
        {
            await AuthentikPeopleReport.Write(output, plan, missing, ct).ConfigureAwait(false);
            var mfaOk = verb != "verify" || await ReportMfa(output, api, declaration, live, requireMfa, ct).ConfigureAwait(false);
            return verb == "verify" && (!plan.Converged || !mfaOk) ? 1 : 0;
        }

        if (missing.Count > 0 || (plan.NeedsPassword.Count > 0 && linksFile is null))
        {
            await output.WriteLineAsync((missing.Count > 0
                ? $"REFUSED declared groups are missing in Authentik, nothing was changed: {string.Join(", ", missing)}"
                : "REFUSED a person still needs a password and links may have to be written; pass --links-file, nothing was changed").AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await Apply(io, api, declaration, plan, groups, linksFile, ct).ConfigureAwait(false);
    }

    private static async Task<int> Apply(InvocationConfiguration io, AuthentikApi api, AuthentikPeopleDeclaration declaration, AuthentikPeoplePlan plan, IReadOnlyDictionary<string, string> groups, string? linksFile, CancellationToken ct)
    {
        var output = io.Output;
        var keys = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var person in plan.Create)
        {
            keys[person.Username] = await AuthentikPeopleWriter.Create(api, person, declaration.DefaultPath, groups, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {person.Username}: created ({string.Join(", ", person.Groups.Select(static group => "+" + group))})".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in plan.Update)
        {
            await AuthentikPeopleWriter.Update(api, change, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {change.Username}: updated {string.Join(", ", change.Differences.Select(static difference => difference.Field).Order(StringComparer.Ordinal))}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in plan.Groups)
        {
            foreach (var group in change.Add)
            {
                await AuthentikPeopleWriter.Join(api, groups[group], change.Pk, ct).ConfigureAwait(false);
                await output.WriteLineAsync($"OK {change.Username}: +{group}".AsMemory(), ct).ConfigureAwait(false);
            }

            foreach (var group in change.Remove)
            {
                await AuthentikPeopleWriter.Leave(api, groups[group], change.Pk, ct).ConfigureAwait(false);
                await output.WriteLineAsync($"OK {change.Username}: -{group}".AsMemory(), ct).ConfigureAwait(false);
            }
        }

        var delivered = await AuthentikPasswordLinks.Deliver(io, api, plan.NeedsPassword, keys, declaration, linksFile, ct).ConfigureAwait(false);
        await output.WriteLineAsync("--- re-verify ---".AsMemory(), ct).ConfigureAwait(false);
        var live = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var final = AuthentikPeoplePlanner.Build(declaration, live);
        await AuthentikPeopleReport.Write(output, final, [], ct).ConfigureAwait(false);
        return final.Converged && delivered ? 0 : 1;
    }

    private static List<string> MissingGroups(AuthentikPeopleDeclaration declaration, IReadOnlyDictionary<string, string> groups)
        => [.. declaration.Members.SelectMany(static person => person.Groups).Distinct(StringComparer.Ordinal).Where(group => !groups.ContainsKey(group)).Order(StringComparer.Ordinal)];

    private static async Task<bool> ReportMfa(TextWriter output, AuthentikApi api, AuthentikPeopleDeclaration declaration, IReadOnlyList<AuthentikAccount> live, bool required, CancellationToken ct)
    {
        if (declaration.AdminGroup is null)
        {
            return true;
        }

        var missing = await AuthentikMfa.MissingAdmins(api, declaration, live, ct).ConfigureAwait(false);
        foreach (var username in missing)
        {
            await output.WriteLineAsync($"{(required ? "DRIFT" : "NOTE")} {username}: {declaration.AdminGroup} member without a confirmed second factor (TOTP or passkey)".AsMemory(), ct).ConfigureAwait(false);
        }

        if (missing.Count == 0)
        {
            await output.WriteLineAsync($"OK every {declaration.AdminGroup} member has a confirmed second factor".AsMemory(), ct).ConfigureAwait(false);
        }

        return missing.Count == 0 || !required;
    }
}
