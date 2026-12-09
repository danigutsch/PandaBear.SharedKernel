namespace SharedKernel.Inventory.Tool;

/// <summary>Which declared SSH keys are missing, whose accounts do not exist yet, and which live keys are not declared.</summary>
/// <param name="Add">Declared keys that the account lacks.</param>
/// <param name="Pending">Declared people with no account yet, who are reported and are not an error.</param>
/// <param name="Undeclared">Live keys of a declared person that the declaration does not list; they are reported and never removed.</param>
internal sealed record ForgejoKeyPlan(IReadOnlyList<ForgejoKeyEntry> Add, IReadOnlyList<string> Pending, IReadOnlyList<ForgejoKeyEntry> Undeclared)
{
    /// <summary>Gets a value indicating whether every declared key of a person with an account is present.</summary>
    internal bool Converged => Add.Count == 0;

    /// <summary>Writes one line per finding.</summary>
    internal async Task Report(TextWriter output, CancellationToken ct)
    {
        foreach (var entry in Add)
        {
            await output.WriteLineAsync($"DRIFT {entry.Login}: declared ssh key {ForgejoKeyMaterial.Fingerprint(entry.Key)} missing (would add)".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var login in Pending)
        {
            await output.WriteLineAsync($"NOTE {login}: declared ssh keys wait for first login".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var entry in Undeclared)
        {
            await output.WriteLineAsync($"NOTE {entry.Login}: live ssh key {ForgejoKeyMaterial.Fingerprint(entry.Key)} not declared (left alone: removal is a human decision)".AsMemory(), ct).ConfigureAwait(false);
        }

        if (Converged)
        {
            await output.WriteLineAsync("OK: every declared ssh key is present".AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
