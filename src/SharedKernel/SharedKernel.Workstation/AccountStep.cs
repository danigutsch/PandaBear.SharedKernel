using System.Runtime.Versioning;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Gives the account that runs the step the declared login shell and umask, and adds it to the declared groups. It never removes the account
/// from a group. A shell that <c>/etc/shells</c> does not list and a group that does not exist stop it before the first change.
/// </summary>
public sealed class AccountStep : IConvergenceStep
{
    private readonly AccountDeclaration _declaration;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The shell, the groups, and the umask. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">Runs <c>usermod</c>: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public AccountStep(AccountDeclaration declaration, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "account";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : StepObservation.Blocked("This step needs Linux.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        var (name, presentShell, comment) = await ReadAccount(cancellationToken).ConfigureAwait(false);
        List<PlannedChange> changes = [];
        if (_declaration.LoginShell is { } shell && shell != presentShell)
        {
            await RequireShell(shell, cancellationToken).ConfigureAwait(false);
            changes.Add(Change($"set the login shell of {name} from {presentShell} to {shell}", "-s", shell, name));
        }

        if (_declaration.Umask is { } umask && WithUmask(comment, umask) is var expected && expected != comment)
        {
            changes.Add(Change($"set the umask of {name} to {umask} from its next login on", "-c", expected, name));
        }

        // WHY: With the name, id reads the database of the host. Without it, it would report the groups of this session.
        var memberships = await Output("/usr/bin/id", "id", cancellationToken, "-G", "--", name).ConfigureAwait(false);
        HashSet<string> numbers = [.. memberships.Split(' ', StringSplitOptions.TrimEntries)];
        foreach (var group in _declaration.Groups)
        {
            var number = await GroupId(group, cancellationToken).ConfigureAwait(false);
            if (!numbers.Contains(number))
            {
                changes.Add(Change($"add {name} to the group {group}{Warning(group)}", "-aG", group, name));
            }
        }

        return StepGuard.Planned(changes);
    }

    // WHY: pam_umask reads the comment field before the default of the distribution, and it runs for logins and for the systemd manager of the
    // account. A UMask of user@.service is replaced by pam_umask, and a file of the shell does not reach the services of the account.
    private static string WithUmask(string comment, string umask)
    {
        const string Key = "umask=";
        const int NamedFields = 4;
        List<string> fields = [.. comment.Split(',').Where(static field => !field.StartsWith(Key, StringComparison.Ordinal))];
        while (fields.Count < NamedFields)
        {
            fields.Add(string.Empty);
        }

        return string.Join(',', [.. fields, Key + umask]);
    }

    private static string Warning(string group) => PrivilegedGroups.IsHarmless(group)
        ? string.Empty
        : PrivilegedGroups.Reason(group) is { } reason ? $", which {reason}" : ", whose rights this command does not know";

    private PlannedChange Change(string description, string option, string value, string name)
    {
        // WHY: usermod reads a word that starts with - as an option. The checks of the shell, the group, and the account name refuse one,
        // and the comment field is the value of -c in any case.
        SshListenerPrograms programs = new(_observer, _privileged, SshListenerPrograms.DefaultLimit);
        return StepGuard.Change(
            description, ChangePrivilege.Elevated, async token => await programs.Run(["/usr/sbin/usermod", option, value, name], token).ConfigureAwait(false));
    }

    /// <summary>Reads the name, the login shell, and the comment field of the account that runs the step from the database of the host, not from the environment.</summary>
    private async Task<(string Name, string Shell, string Comment)> ReadAccount(CancellationToken cancellationToken)
    {
        var output = await Output("/usr/bin/id", "id", cancellationToken, "-u").ConfigureAwait(false);
        var number = output.Trim();
        if (number == "0")
        {
            throw new InvalidOperationException("This step must run as the account that it changes, not as root.");
        }

        if (number.Length == 0 || !number.All(char.IsAsciiDigit))
        {
            throw new InvalidOperationException("id does not report the number of the account.");
        }

        var row = await Output("/usr/bin/getent", "getent passwd", cancellationToken, "passwd", number).ConfigureAwait(false);
        return row.TrimEnd('\n').Split(':') is [var name, _, var owner, _, var comment, _, var shell] && owner == number && DeclarationRules.IsName(name, "_.-")
            ? (name, shell, comment)
            : throw new InvalidOperationException($"getent does not report the account {number}.");
    }

    [SupportedOSPlatform("linux")]
    private async Task RequireShell(string shell, CancellationToken cancellationToken)
    {
        const string List = "/etc/shells";
        var isPresent = await SystemFile.RequireProtected(_observer, SystemRoot, List, cancellationToken).ConfigureAwait(false);
        var listed = isPresent ? await File.ReadAllLinesAsync(Path.Join(SystemRoot, List), cancellationToken).ConfigureAwait(false) : [];
        if (!listed.Contains(shell, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"{List} does not list {shell}.");
        }

        var program = Path.Join(SystemRoot, shell);
        if (!File.Exists(program)
            || !File.GetUnixFileMode(File.ResolveLinkTarget(program, returnFinalTarget: true)?.FullName ?? program).HasFlag(UnixFileMode.OtherExecute))
        {
            throw new InvalidOperationException($"{shell} is not a program that every account can run.");
        }
    }

    private async Task<string> GroupId(string group, CancellationToken cancellationToken)
    {
        var output = await _observer.Run(HostProgram.StartInfo("/usr/bin/getent", "group", group), null, cancellationToken).ConfigureAwait(false);
        if (output.ExitCode == 2)
        {
            throw new InvalidOperationException($"The group {group} does not exist.");
        }

        if (output.ExitCode != 0 || output.StandardOutput.Split(':') is not [var name, _, var number, ..] || name != group)
        {
            throw HostProgram.Failed($"getent group {group}", output);
        }

        return number == "0" && group != PrivilegedGroups.Root
            ? throw new InvalidOperationException($"The group {group} has the number 0, so it is the group of root under another name.")
            : number;
    }

    private async Task<string> Output(string program, string action, CancellationToken cancellationToken, params string[] arguments) =>
        await HostProgram.Output(_observer, HostProgram.StartInfo(program, arguments), action, cancellationToken).ConfigureAwait(false);
}
