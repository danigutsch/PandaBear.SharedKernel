using System.Diagnostics;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Runs the declared setup commands of one phase as the current account, without a shell and never elevated. A command is needed while its
/// condition does not hold. Observing starts only the program of the condition.
/// </summary>
/// <param name="commands">The declared commands of the phase.</param>
/// <param name="programs">The selected programs, which know the Homebrew prefix and the search paths.</param>
/// <param name="host">The host.</param>
internal sealed class SetupCommandSetup(IReadOnlyList<SetupCommand> commands, PackagePrograms programs, PackageSetupHost host)
{
    private const string HomePrefix = "~/";
    private readonly IProcessRunner _observer = programs.Wrap(host.Observer);
    private readonly IProcessRunner _installer = programs.Wrap(host.Installer, changes: true);

    /// <summary>Lists the commands whose condition does not hold. One whose program is in the Homebrew prefix of an excluded account is left out.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        SetupCommand[] applicable = [.. commands.Where(command => !IsExcluded(command.Unless.Program) && !IsExcluded(command.Run.Program))];
        if (applicable.Length == 0)
        {
            return SetupObservation.Nothing;
        }

        if (Refusal() is { } refusal)
        {
            return SetupObservation.Unknown($"{refusal}: {string.Join(", ", applicable.Select(static command => command.Name))}.");
        }

        List<SetupStep> steps = [];
        List<string> problems = [];
        foreach (var command in applicable)
        {
            var state = await Check(command, cancellationToken).ConfigureAwait(false);
            if (state.Problem is { } problem)
            {
                problems.Add(problem);
            }
            else if (!state.IsMet)
            {
                steps.Add(new SetupStep(
                    $"run the setup command {command.Name}: {command.Run}",
                    PackageChangePrivilege.Unprivileged,
                    async token => await Apply(command, token).ConfigureAwait(false)));
            }
        }

        return new SetupObservation(steps, problems);
    }

    private bool IsExcluded(string program) => PackagePrograms.IsWithin(program, programs.ExcludedHomebrewPrefix);

    private string? Refusal()
    {
        if (host.RunsElevated)
        {
            return "setup commands are refused in an elevated process; run again without elevation";
        }

        return host.EffectivePlatform.StartsWith("win-", StringComparison.Ordinal)
            ? $"setup commands need Linux or macOS, and this host is {host.EffectivePlatform}"
            : null;
    }

    /// <summary>Runs a command once and requires that its condition then holds. Nothing starts while <c>sudo</c> keeps the credentials of an earlier command.</summary>
    private async Task<Result> Apply(SetupCommand command, CancellationToken cancellationToken)
    {
        if (host.HomebrewSudo.MayHaveCredentials && await host.HomebrewSudo.End(CancellationToken.None).ConfigureAwait(false) is { IsFailure: true } kept)
        {
            return kept;
        }

        // WHY: An earlier command or package can have met the condition since the phase was read, and a second initializer could do harm.
        var state = await Check(command, cancellationToken).ConfigureAwait(false);
        if (state is { Problem: not null } or { IsMet: true })
        {
            return state.Problem is null ? Result.Ok() : Result.Error(state.Problem);
        }

        // WHY: The command itself can bring a program below the home directory, but an inventory without its program says nothing about what exists.
        if (state.IsMissing && (command.Unless.HasOutput == true || !IsBelowHome(command.Unless.Program)))
        {
            return Result.Error($"{command.Name}: {command.Unless.Program} does not exist, so the state cannot be read and nothing was run.");
        }

        var (path, failure) = Locate(command.Name, command.Run.Program);
        if (path is null)
        {
            return Result.Error(failure ?? $"{command.Name}: {command.Run.Program} does not exist.");
        }

        var run = await Run(path, command.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            return run;
        }

        state = await Check(command, cancellationToken).ConfigureAwait(false);
        return state.IsMet
            ? Result.Ok()
            : Result.Error(state.Problem ?? $"{command.Run.Program} ended successfully, but the condition of {command.Name} is still not met.");
    }

    /// <summary>Starts a command, and then makes <c>sudo</c> forget the credentials that it can have cached, also when it failed or the run is canceled.</summary>
    private async Task<Result> Run(string path, SetupCommandProgram program, CancellationToken cancellationToken)
    {
        var ended = Result.Ok();
        string? failure;
        host.HomebrewSudo.Started();
        try
        {
            (_, failure) = await PackageReaderSupport.Run(_installer, Describe(path, program.Arguments), program.Program, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // WHY: The canceled token of the run would stop sudo -k too. After an exception, the end of the phase reports credentials that stay.
            ended = await host.HomebrewSudo.End(CancellationToken.None).ConfigureAwait(false);
        }

        string[] failures = [.. new[] { failure, ended.ErrorDetails?.Detail }.OfType<string>()];
        return failures.Length == 0 ? Result.Ok() : Result.Error(string.Join(' ', failures));
    }

    /// <summary>
    /// Runs the check. A failure is an answer for a check of the exit code or of the text that a tool prints, because an incomplete tool fails
    /// too. It is none for an inventory, or when the program did not end by itself.
    /// </summary>
    private async Task<SetupCommandState> Check(SetupCommand command, CancellationToken cancellationToken)
    {
        var condition = command.Unless;
        var (path, problem) = Locate(command.Name, condition.Program);
        if (path is null)
        {
            return new SetupCommandState(IsMissing: problem is null, Problem: problem);
        }

        ProcessOutput output;
        try
        {
            output = await _observer.Run(Describe(path, condition.Arguments), null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            return new SetupCommandState(Problem: $"{command.Name}: {condition.Program} could not run: {exception.Message}");
        }

        if (output.ExitCode == 0)
        {
            return new SetupCommandState(condition.IsMetBy(output.StandardOutput));
        }

        return condition.HasOutput == true || EndedBySignal(output.ExitCode)
            ? new SetupCommandState(Problem: $"{command.Name}: {PackageReaderSupport.Failed(condition.Program, output.ExitCode, output.StandardError)}")
            : new SetupCommandState();
    }

    /// <summary>Reports whether an exit code is 128 and the number of a signal, as Unix hosts report a program that a signal ended.</summary>
    private static bool EndedBySignal(int exitCode) => exitCode is > 128 and < 160;

    private static bool IsBelowHome(string program) => program.StartsWith(HomePrefix, StringComparison.Ordinal);

    /// <summary>Returns the path of a program that no other account can change, or why it is not started. Both are <see langword="null"/> when it does not exist.</summary>
    private (string? Path, string? Problem) Locate(string name, string program)
    {
        if (IsBelowHome(program) && host.HomeDirectory == Path.GetPathRoot(host.HomeDirectory))
        {
            return (null, $"{name}: {program} is not used, because the home directory is unknown.");
        }

        var path = IsBelowHome(program) ? Path.Join(host.HomeDirectory, program[HomePrefix.Length..]) : program;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                UnixTrustedProgram.Require(path, programs.AccountHomebrewPrefix);
            }

            return (path, null);
        }
        catch (FileNotFoundException)
        {
            return (null, null);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return (null, $"{name}: {program} is not started: {exception.Message}");
        }
    }

    private ProcessStartInfo Describe(string path, string[]? arguments)
    {
        var start = PackageReaderSupport.CreateStartInfo(path, arguments ?? []);
        start.WorkingDirectory = host.HomeDirectory;
        return start;
    }
}
