using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Compares the processors, the memory, and the journal limits of a WSL distribution with the declaration. It changes nothing.</summary>
public sealed class WslHealthCheck
{
    private readonly WslDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the check.</summary>
    /// <param name="declaration">The conditions, at least one in <c>health</c> or <c>journal</c>.</param>
    /// <param name="runner">Runs <c>nproc</c> and <c>systemd-analyze</c>, which only read. Give it a time limit.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid or has no condition.</exception>
    public WslHealthCheck(WslDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        var hasCondition = declaration.Journal.Count > 0 || declaration.Health is { Processors: not null } or { MinMemoryKiB: not null } or { MaxMemoryKiB: not null };
        DeclarationRules.ThrowIfInvalid(declaration.Problem ?? (hasCondition ? null : "health must have a condition, or journal a limit."), nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Checks every condition. One that cannot be observed is a problem too, and the others are still checked.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The problems, or an empty list for a healthy distribution.</returns>
    /// <exception cref="InvalidOperationException">The host is not a WSL distribution.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<IReadOnlyList<string>> Run(CancellationToken cancellationToken)
    {
        await WslHost.Require(SystemRoot, cancellationToken).ConfigureAwait(false);
        List<string> problems = [];
        if (_declaration.Health?.Processors is { } processors)
        {
            await Observe("The number of processors", async () => await Processors(processors, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (_declaration.Health is { MinMemoryKiB: not null } or { MaxMemoryKiB: not null })
        {
            await Observe("The memory", async () => await Memory(_declaration.Health, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (_declaration.Journal.Count > 0)
        {
            await Observe("The limits of the journal", async () => await Journal(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }

        return problems.AsReadOnly();

        async Task Observe(string subject, Func<Task<string?>> check)
        {
            try
            {
                if (await check().ConfigureAwait(false) is { } problem)
                {
                    problems.Add(problem);
                }
            }
            catch (Exception exception) when (StepGuard.IsHostFailure(exception))
            {
                problems.Add($"{subject} could not be observed.");
            }
        }
    }

    private async Task<string?> Processors(int declared, CancellationToken cancellationToken)
    {
        var output = await HostProgram.Output(_runner, HostProgram.StartInfo("/usr/bin/nproc"), "nproc", cancellationToken).ConfigureAwait(false);
        var actual = Number(output.Trim());
        return actual == declared ? null : string.Create(CultureInfo.InvariantCulture, $"The distribution has {actual} processors, and {declared} are declared.");
    }

    private async Task<string?> Memory(WslHealthDeclaration declared, CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(Path.Join(SystemRoot, "proc/meminfo"), cancellationToken).ConfigureAwait(false);
        var fields = lines.Where(static line => line.StartsWith("MemTotal:", StringComparison.Ordinal))
            .Select(static line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
        if (fields is not [["MemTotal:", var number, "kB"]])
        {
            throw new InvalidOperationException("/proc/meminfo has no MemTotal that can be read.");
        }

        var actual = Number(number);
        return actual < declared.MinMemoryKiB || actual > declared.MaxMemoryKiB
            ? string.Create(CultureInfo.InvariantCulture, $"The distribution has {actual} KiB of memory, which is outside the declared range.")
            : null;
    }

    private async Task<string?> Journal(CancellationToken cancellationToken)
    {
        var effective = await JournalLimits.Effective(_runner, SystemRoot, cancellationToken).ConfigureAwait(false);
        var differences = JournalLimits.Differences(_declaration.Journal, effective);
        return differences.Length == 0 ? null : $"These limits of the journal differ from the declaration: {string.Join(", ", differences)}.";
    }

    private static long Number(string text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        ? number
        : throw new InvalidOperationException("The host printed no number.");
}
