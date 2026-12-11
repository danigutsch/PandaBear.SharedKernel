using System.CommandLine;
using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Converges the declared people into one organization team. A declared person who has never logged in has no account yet and is reported as
/// pending first login, not as an error. People in the team who are not declared are reported and never removed. Declared SSH keys are added to
/// existing accounts and compared by type and body; live keys that are not declared are reported and never removed, and a key that another
/// account already holds is refused by Forgejo and fails the run without moving it.
/// </summary>
internal sealed class ForgejoAccessOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ForgejoSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>plan</c>, <c>apply</c> and <c>verify</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommands(Command parent, ForgejoAccessOperator? operation = null)
    {
        var worker = operation ?? new();
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned Forgejo declaration with an access section and an API token reference." };
            var command = new Command(verb, verb switch
            {
                "plan" => "Read team membership and report who apply would add.",
                "apply" => "Add the declared people who have an account, then read back and require a match. Never removes anyone.",
                _ => "Read team membership and exit 1 when a declared person with an account is missing."
            }) { site };
            command.SetAction((args, ct) => worker.session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("access", static declared => declared.Owners is not null, static _ => ForgejoRole.SiteAdmin),
                (api, declared, token) => Execute(args.InvocationConfiguration.Output, api, declared.Owners!, verb, token), ct));
            parent.Subcommands.Add(command);
        }
    }

    private static async Task<ForgejoAccessPlan> Build(ForgejoApi api, ForgejoOwnersDeclaration declaration, CancellationToken ct)
    {
        var teams = await api.List($"orgs/{Uri.EscapeDataString(declaration.Organization)}/teams", ct).ConfigureAwait(false);
        var team = teams.FirstOrDefault(entry => string.Equals(ForgejoApi.OptionalText(entry, "name"), declaration.Team, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The organization has no team with the declared name.");
        var id = team["id"] is JsonValue { } value && value.TryGetValue<long>(out var number) && number > 0 ? number : throw new InvalidDataException("The team has no identifier.");
        var accounts = (await api.List("admin/users", ct).ConfigureAwait(false)).Select(static user => ForgejoApi.Text(user, "login")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var members = (await api.List($"teams/{id.ToString(CultureInfo.InvariantCulture)}/members", ct).ConfigureAwait(false)).Select(static user => ForgejoApi.Text(user, "login")).ToArray();
        var memberSet = members.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var declared = declaration.Members.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keys = declaration.Keys.Count > 0 ? await ForgejoKeyPlanner.Build(api, declaration.Keys, accounts, ct).ConfigureAwait(false) : null;
        return new(id,
            [.. declaration.Members.Where(login => accounts.Contains(login) && !memberSet.Contains(login))],
            [.. declaration.Members.Where(login => !accounts.Contains(login))],
            [.. declaration.Members.Where(memberSet.Contains)],
            [.. members.Where(login => !declared.Contains(login)).Order(StringComparer.OrdinalIgnoreCase)],
            keys);
    }

    private static async Task<int> Execute(TextWriter output, ForgejoApi api, ForgejoOwnersDeclaration declaration, string verb, CancellationToken ct)
    {
        var plan = await Build(api, declaration, ct).ConfigureAwait(false);
        if (verb != "apply")
        {
            await plan.Report(output, declaration, ct).ConfigureAwait(false);
            return verb == "verify" && !plan.Converged ? 1 : 0;
        }

        foreach (var login in plan.Add)
        {
            await api.Send(HttpMethod.Put, $"teams/{plan.TeamId.ToString(CultureInfo.InvariantCulture)}/members/{Uri.EscapeDataString(login)}", null, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {login}: added to {declaration.Organization}/{declaration.Team}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var entry in plan.Keys?.Add ?? [])
        {
            await AddKey(output, api, entry, ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync("--- re-verify ---".AsMemory(), ct).ConfigureAwait(false);
        var final = await Build(api, declaration, ct).ConfigureAwait(false);
        await final.Report(output, declaration, ct).ConfigureAwait(false);
        return final.Converged ? 0 : 1;
    }

    private static async Task AddKey(TextWriter output, ForgejoApi api, ForgejoKeyEntry entry, CancellationToken ct)
    {
        var body = new JsonObject { ["title"] = ForgejoKeyMaterial.Title(entry.Login, entry.Key), ["key"] = entry.Key };
        try
        {
            await api.Send(HttpMethod.Post, $"admin/users/{Uri.EscapeDataString(entry.Login)}/keys", body, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            await output.WriteLineAsync($"FAIL {entry.Login}: ssh key {ForgejoKeyMaterial.Fingerprint(entry.Key)} was refused by Forgejo and nothing was moved. A key that another account already holds is refused this way.".AsMemory(), ct).ConfigureAwait(false);
            throw;
        }

        await output.WriteLineAsync($"OK {entry.Login}: ssh key {ForgejoKeyMaterial.Fingerprint(entry.Key)} added".AsMemory(), ct).ConfigureAwait(false);
    }
}
