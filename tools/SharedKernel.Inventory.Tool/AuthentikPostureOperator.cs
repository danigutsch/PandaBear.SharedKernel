using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reports what protects the accounts that Authentik can be asked about, worst first: a declared administrator with no confirmed second factor, and a set of
/// paper recovery codes that is spent or nearly spent. It only reads, and it exits 1 when it finds any gap. No code value reaches the output, because a
/// report that leaked recovery codes would be a worse failure than the one it checks for.
/// </summary>
internal static class AuthentikPostureOperator
{
    private const int LowCodes = 2;

    /// <summary>Registers <c>posture</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, AuthentikSession session)
    {
        var site = new SiteOption(AuthentikPeopleCommandLine.SiteDescription);
        var command = new Command("posture", "Report, worst first, the declared administrators with no confirmed second factor and the paper-code sets that are spent or nearly spent. Read-only; exits 1 when there is any finding.") { site };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("people", static declared => declared.People is not null, AuthentikRole.Operator),
            async (api, declared, token) => await Report(args.InvocationConfiguration.Output, api, declared.People!, token).ConfigureAwait(false), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static async Task<int> Report(TextWriter output, AuthentikApi api, AuthentikPeopleDeclaration declaration, CancellationToken ct)
    {
        var live = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var findings = new List<AuthentikPostureFinding>();
        var admins = 0;
        if (declaration.AdminGroup is { } group)
        {
            admins = declaration.Members.Count(person => person.Groups.Contains(group, StringComparer.Ordinal));
            var missing = await AuthentikMfa.MissingAdmins(api, declaration, live, ct).ConfigureAwait(false);
            findings.AddRange(missing
                .Select(name => new AuthentikPostureFinding(name, "no_second_factor", $"{name} is in {group} with no confirmed second factor -> enroll one")));
            await output.WriteLineAsync($"accounts: {admins} declared {group} member(s), verified via authentik".AsMemory(), ct).ConfigureAwait(false);
        }
        else
        {
            await output.WriteLineAsync("accounts: no people.adminGroup declared, administrator second factors are not checked".AsMemory(), ct).ConfigureAwait(false);
        }

        var codes = await AuthentikPaperCodes.Count(api, live, ct).ConfigureAwait(false);
        findings.AddRange(codes.Where(static pair => pair.Value <= LowCodes).Select(static pair => pair.Value == 0
            ? new AuthentikPostureFinding(pair.Key, "recovery_codes_exhausted", $"{pair.Key} has no paper code left -> rotate the set and re-file the packet")
            : new AuthentikPostureFinding(pair.Key, "recovery_codes_uncounted", $"{pair.Key} has {pair.Value} paper code(s) left -> re-issue before the next one is spent")));
        if (findings.Count == 0)
        {
            await output.WriteLineAsync($"0 findings across {admins} administrator(s) and {codes.Count} paper-code set(s): every gap is closed".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        foreach (var finding in findings.OrderBy(static finding => Array.IndexOf(AuthentikPostureFinding.Ranked, finding.Id)).ThenBy(static finding => finding.Account, StringComparer.Ordinal))
        {
            await output.WriteLineAsync($"  {finding.Account,-24}  {finding.Id,-26}  {finding.Action}".AsMemory(), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync($"{findings.Count} finding(s), worst first".AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }
}
