using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes Windows prefer 127.0.0.1 to ::1 for <c>localhost</c>, with one prefix policy for the IPv4 loopback addresses. IPv6 stays on, and the order of all
/// other addresses stays the same. The step never changes another row, and it stores the policy for the next restart only beside all rows in use.
/// </summary>
public sealed class LoopbackOrderStep : IConvergenceStep
{
    /// <summary>The policy: a higher precedence than ::1, and the label that Windows gives to all IPv4 addresses.</summary>
    private static readonly PrefixPolicy Wanted = PrefixPolicy.Create("::ffff:127.0.0.0/104", 60, 4);

    private static readonly PrefixPolicy Loopback = PrefixPolicy.Create("::1/128", 50, 0);

    /// <summary>The rows without which the table of Windows is damaged. Their values can differ, because an administrator can change them.</summary>
    private static readonly PrefixPolicy[] Essential = [Loopback, PrefixPolicy.Create("::/0", 40, 1), PrefixPolicy.Create("::ffff:0:0/96", 35, 4)];

    private readonly PrefixPolicies _policies;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="runner">Runs <c>netsh</c>. An apply needs an elevated process.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public LoopbackOrderStep(LoopbackOrderDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _policies = new PrefixPolicies(runner);
    }

    /// <inheritdoc />
    public string Name => "loopback-order";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        var (active, persistent) = await Read(cancellationToken).ConfigureAwait(false);
        var used = Find(active, Wanted);
        List<PlannedChange> changes = [];

        // WHY: As soon as one row is stored, Windows starts with the stored rows alone. The policy is therefore stored last, and never without the others.
        if (Missing(active, persistent) is { Length: > 0 } missing)
        {
            changes.Add(Change($"store the {missing.Length} prefix policies in use for the next restart, unchanged", async token => await Store(active, token).ConfigureAwait(false)));
        }

        if (used?.Matches(Wanted) != true)
        {
            changes.Add(Change(
                $"use the prefix policy {Wanted}",
                async token => await _policies.Write(used is null ? "add" : "set", Wanted, PrefixPolicies.Active, token).ConfigureAwait(false)));
        }

        if (Find(persistent, Wanted)?.Matches(Wanted) != true)
        {
            changes.Add(Change($"store the prefix policy {Wanted} for the next restart", StoreWanted));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private static PlannedChange Change(string description, Func<CancellationToken, Task> apply) => StepGuard.Change(description, ChangePrivilege.Elevated, apply);

    private static PrefixPolicy? Find(PrefixPolicy[] table, PrefixPolicy row) => Array.Find(table, other => other.Prefix == row.Prefix);

    /// <summary>Returns the rows in use, other than the one of this step, whose prefix is not stored. A stored one keeps its values.</summary>
    private static PrefixPolicy[] Missing(PrefixPolicy[] active, PrefixPolicy[] persistent) =>
        [.. active.Where(row => row.Prefix != Wanted.Prefix && Find(persistent, row) is null)];

    /// <summary>Reads both tables, and refuses those that the policy would damage further or that keep ::1 first.</summary>
    /// <exception cref="InvalidOperationException">A table is refused or cannot be read.</exception>
    private async Task<(PrefixPolicy[] Active, PrefixPolicy[] Persistent)> Read(CancellationToken cancellationToken)
    {
        var active = await _policies.Read(PrefixPolicies.Active, cancellationToken).ConfigureAwait(false);
        var persistent = await _policies.Read(PrefixPolicies.Persistent, cancellationToken).ConfigureAwait(false);
        if (Array.Find(Essential, row => Find(active, row) is null) is { } absent)
        {
            throw new InvalidOperationException(
                $"The prefix policies of Windows in use have no row {absent.Text}, so nothing was stored. Restore the rows that Windows starts with first.");
        }

        return (Find(active, Loopback) is { } used && used.Precedence >= Wanted.Precedence ? used : Find(persistent, Loopback)) is { } first
            && first.Precedence >= Wanted.Precedence
            ? throw new InvalidOperationException($"The prefix policy {first} keeps ::1 first. Give it a precedence below {Wanted.Precedence}.")
            : (active, persistent);
    }

    /// <summary>Stores the rows in use that are not stored yet.</summary>
    private async Task Store(PrefixPolicy[] planned, CancellationToken cancellationToken)
    {
        var (active, persistent) = await Read(cancellationToken).ConfigureAwait(false);
        if (!active.SequenceEqual(planned))
        {
            throw new InvalidOperationException("The prefix policies changed after they were read, and nothing was changed. Run the command again.");
        }

        var missing = Missing(active, persistent);
        foreach (var row in missing)
        {
            // WHY: The row is in use, and Windows refuses to add a prefix that it has.
            await _policies.Write("set", row, PrefixPolicies.Persistent, cancellationToken).ConfigureAwait(false);
        }

        await RequireStored(missing, cancellationToken).ConfigureAwait(false);
    }

    private async Task StoreWanted(CancellationToken cancellationToken)
    {
        var (active, persistent) = await Read(cancellationToken).ConfigureAwait(false);
        if (Find(active, Wanted)?.Matches(Wanted) != true || Missing(active, persistent).Length > 0)
        {
            throw new InvalidOperationException($"The prefix policies changed meanwhile, and {Wanted.Text} was not stored. Run the command again.");
        }

        await _policies.Write("set", Wanted, PrefixPolicies.Persistent, cancellationToken).ConfigureAwait(false);
        await RequireStored([Wanted], cancellationToken).ConfigureAwait(false);
    }

    private async Task RequireStored(PrefixPolicy[] rows, CancellationToken cancellationToken)
    {
        var persistent = await _policies.Read(PrefixPolicies.Persistent, cancellationToken).ConfigureAwait(false);
        if (Array.Find(rows, row => Find(persistent, row)?.Matches(row) != true) is { } lost)
        {
            throw new InvalidOperationException($"Windows did not store the prefix policy {lost}. Do not restart before an apply succeeds.");
        }
    }
}
