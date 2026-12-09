using System.Globalization;
namespace SharedKernel.Inventory.Tool;

/// <summary>Who must be added to a team, who cannot be yet, and who is in it without being declared.</summary>
/// <param name="TeamId">The identifier of the team on the instance.</param>
/// <param name="Add">Declared people who have an account and are not in the team.</param>
/// <param name="Pending">Declared people with no account yet, who are reported and are not an error.</param>
/// <param name="Present">Declared people already in the team.</param>
/// <param name="Undeclared">People in the team who are not declared; they are reported and never removed.</param>
/// <param name="Keys">The SSH key findings, or <see langword="null"/> when the declaration lists no keys.</param>
internal sealed record ForgejoAccessPlan(long TeamId, IReadOnlyList<string> Add, IReadOnlyList<string> Pending, IReadOnlyList<string> Present, IReadOnlyList<string> Undeclared, ForgejoKeyPlan? Keys = null)
{
    /// <summary>Gets a value indicating whether every declared person who has an account is in the team and holds every declared key.</summary>
    internal bool Converged => Add.Count == 0 && (Keys?.Converged ?? true);

    /// <summary>Writes one line per finding.</summary>
    internal async Task Report(TextWriter output, ForgejoOwnersDeclaration declaration, CancellationToken ct)
    {
        var team = $"{declaration.Organization}/{declaration.Team}";
        foreach (var login in Add)
        {
            await output.WriteLineAsync($"DRIFT {login}: not in {team} (would add)".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var login in Pending)
        {
            await output.WriteLineAsync($"NOTE {login}: pending first login (no Forgejo account yet)".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var login in Undeclared)
        {
            await output.WriteLineAsync($"NOTE {login}: in {team} but not declared (left alone: removal is a human decision)".AsMemory(), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync((Add.Count == 0 ? $"OK: every declared person with an account is in {team}" : $"DRIFT: {Add.Count.ToString(CultureInfo.InvariantCulture)} person(s) missing from {team}").AsMemory(), ct).ConfigureAwait(false);

        if (Keys is not null)
        {
            await Keys.Report(output, ct).ConfigureAwait(false);
        }
    }
}
