using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, creates and independently confirms the declared people's accounts, and reports every undeclared account without touching it.</summary>
internal sealed class HomeAssistantAccountsReconciliation(HomeAssistantContext context)
{
    /// <summary>Reads the accounts and reports pending work; <c>apply</c> changes the appliance only after every credential is available.</summary>
    /// <exception cref="InvalidDataException">The owner login failed or a credential is missing.</exception>
    /// <exception cref="ReadbackMismatchException">The fresh readback still shows drift.</exception>
    public async Task<int> Execute(string verb, bool reset, CancellationToken ct)
    {
        var people = context.Site.People ?? throw new InvalidDataException("No people are declared.");
        // WHY: An administrator may create accounts and their local credentials (confirmed against a running appliance); changing another account's password is owner-only.
        var role = verb == "apply" && reset ? HomeAssistantRole.Owner : HomeAssistantRole.Administrator;
        var token = await context.Login(role, ct).ConfigureAwait(false);
        var users = await Read(token, role, ct).ConfigureAwait(false);
        var actions = HomeAssistantAccountPlanner.Plan(people, users, reset);
        await Report(actions, HomeAssistantAccountPlanner.Undeclared(people, users), ct).ConfigureAwait(false);
        if (verb != "apply" || actions.Count == 0)
        {
            return verb == "verify" && actions.Count > 0 ? 1 : 0;
        }

        if (actions.Any(static action => action.Kind == HomeAssistantAccountAction.RefuseOwner))
        {
            await context.Output.WriteLineAsync("A declared login is the permanent owner. Nothing was changed.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        // WHY: Every password is read before the first write, so a missing credential changes nothing.
        var passwords = actions.Where(static action => action.Kind is HomeAssistantAccountAction.Create or HomeAssistantAccountAction.SetPassword)
            .ToDictionary(static action => action.Person.Username, action => context.Credential(action.Person.PasswordRef), StringComparer.Ordinal);
        var writer = await HomeAssistantSession.Open(context.Site, token, role, ct).ConfigureAwait(false);
        await using (writer.ConfigureAwait(false))
        {
            await HomeAssistantAccountWriter.Apply(writer, actions, passwords, context.Output, ct).ConfigureAwait(false);
        }

        await Confirm(role, people, passwords, ct).ConfigureAwait(false);
        await context.Output.WriteLineAsync("Accounts verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private async Task<IReadOnlyList<HomeAssistantUser>> Read(string token, HomeAssistantRole role, CancellationToken ct)
    {
        var session = await HomeAssistantSession.Open(context.Site, token, role, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            return await HomeAssistantAccountWriter.List(session, ct).ConfigureAwait(false);
        }
    }

    private async Task Report(IReadOnlyList<HomeAssistantAccountAction> actions, IReadOnlyList<string> undeclared, CancellationToken ct)
    {
        foreach (var action in actions)
        {
            await context.Output.WriteLineAsync($"{action.Kind}: {action.Person.Username}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var login in undeclared)
        {
            await context.Output.WriteLineAsync($"undeclared: {login}".AsMemory(), ct).ConfigureAwait(false);
        }

        await context.Output.WriteLineAsync((actions.Count == 0 ? "No changes." : $"{actions.Count} change(s) pending.").AsMemory(), ct).ConfigureAwait(false);
    }

    /// <exception cref="InvalidDataException">A created or reset person cannot log in with the declared password.</exception>
    /// <exception cref="ReadbackMismatchException">The fresh listing still differs.</exception>
    private async Task Confirm(HomeAssistantRole role, IReadOnlyList<HomeAssistantPerson> people, Dictionary<string, string> passwords, CancellationToken ct)
    {
        var users = await Read(await context.Login(role, ct).ConfigureAwait(false), role, ct).ConfigureAwait(false);
        if (HomeAssistantAccountPlanner.Plan(people, users, false).Count > 0)
        {
            throw new ReadbackMismatchException("Independent account readback did not confirm the change.");
        }

        foreach (var (login, password) in passwords)
        {
            await context.Api.Login(login, password, ct).ConfigureAwait(false);
        }
    }
}
