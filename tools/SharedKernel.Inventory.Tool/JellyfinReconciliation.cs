namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, applies and verifies the declared state, and for <c>apply</c> signs in afresh to prove it.</summary>
internal sealed class JellyfinReconciliation(JellyfinApi api, JellyfinSite site, IReadOnlyDictionary<string, string> secrets)
{
    private readonly JellyfinAdministratorSignIn signIn = new(api, site.Administrator, secrets[site.Administrator.PasswordRef],
        site.Administrator.PreviousPasswordRef is { } reference && secrets.TryGetValue(reference, out var previous) ? previous : null);

    /// <summary>Reports pending work and, for <c>apply</c>, completes it and requires an independent readback to match.</summary>
    /// <param name="output">Receives every report line.</param>
    /// <param name="verb"><c>plan</c>, <c>apply</c> or <c>verify</c>.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <exception cref="InvalidDataException">The credential is refused.</exception>
    /// <exception cref="ReadbackMismatchException">The readback after <c>apply</c> still differs.</exception>
    internal async Task<int> Execute(TextWriter output, string verb, CancellationToken ct)
    {
        var apply = verb == "apply";
        if (await api.WizardPending(ct).ConfigureAwait(false))
        {
            if (!apply)
            {
                await Report(output, verb, [new(Pending(), null)], ct).ConfigureAwait(false);
                return verb == "plan" ? 0 : 1;
            }

            await new JellyfinWizardRunner(api, site, secrets[site.Administrator.PasswordRef]).Run(ct).ConfigureAwait(false);
            await output.WriteLineAsync($"CONVERGED startup wizard and administrator {site.Administrator.Name}".AsMemory(), ct).ConfigureAwait(false);
        }

        var (session, rotating) = await signIn.Open(apply, ct).ConfigureAwait(false);
        var changes = await new JellyfinPlanner(api, site, secrets).Plan(session, ct).ConfigureAwait(false);
        if (!apply)
        {
            return await Report(output, verb, rotating ? [new(["administrator password: the server still holds the previous generation"], null), .. changes] : changes, ct).ConfigureAwait(false);
        }

        if (rotating)
        {
            await output.WriteLineAsync("CONVERGED administrator password moved to the declared generation".AsMemory(), ct).ConfigureAwait(false);
        }

        return await Converge(output, changes, ct).ConfigureAwait(false);
    }

    private async Task<int> Converge(TextWriter output, IReadOnlyList<JellyfinChange> changes, CancellationToken ct)
    {
        foreach (var change in changes.Where(static change => change.Apply is not null))
        {
            await change.Apply!(ct).ConfigureAwait(false);
            foreach (var line in change.Descriptions)
            {
                await output.WriteLineAsync($"CONVERGED {line}".AsMemory(), ct).ConfigureAwait(false);
            }
        }

        var readback = await signIn.Readback(ct).ConfigureAwait(false);
        var remaining = await new JellyfinPlanner(api, site, secrets).Plan(readback, ct).ConfigureAwait(false);
        if (await api.WizardPending(ct).ConfigureAwait(false) || remaining.Count > 0)
        {
            await Report(output, "verify", remaining, ct).ConfigureAwait(false);
            throw new ReadbackMismatchException("The independent readback after apply did not match the declaration.");
        }

        await output.WriteLineAsync("Jellyfin verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Report(TextWriter output, string verb, IReadOnlyList<JellyfinChange> changes, CancellationToken ct)
    {
        if (changes.Count == 0)
        {
            await output.WriteLineAsync((verb == "verify" ? "OK Jellyfin matches the declaration." : "No changes.").AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        var label = verb == "plan" ? "PENDING" : "DRIFT";
        foreach (var change in changes)
        {
            foreach (var line in change.Descriptions)
            {
                await output.WriteLineAsync($"{label} {line}".AsMemory(), ct).ConfigureAwait(false);
            }
        }

        return verb == "plan" ? 0 : 1;
    }

    private string[] Pending() => [$"startup wizard: never completed; the wizard, administrator {site.Administrator.Name} and remote access are created, then {Declared()} are compared"];

    private string Declared()
        => string.Join(", ", site.Settings.Select(static settings => settings.Document).Concat(site.Roster is null ? [] : ["accounts"]).Concat(site.Libraries.Count > 0 ? ["libraries"] : []).DefaultIfEmpty("nothing else"));
}
