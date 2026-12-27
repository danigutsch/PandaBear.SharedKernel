using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Runs the programs that set a guest up, and shows what they print only in a safe form.</summary>
/// <param name="observer">Runs the programs that only read, as the account.</param>
/// <param name="privileged">Runs the programs of root.</param>
/// <param name="systemRoot">The directory that holds the files of the system.</param>
internal sealed class GuestPrograms(IProcessRunner observer, IProcessRunner privileged, string systemRoot)
{
    /// <summary>The program that lists the signatures of a device.</summary>
    public const string Signatures = "/usr/sbin/wipefs";

    /// <summary>How long a program of root may run. The download of an image takes the longest.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    /// <summary>Gets what runs the programs that only read.</summary>
    public IProcessRunner Observer => observer;

    /// <summary>Gets the directory that holds the files of the system.</summary>
    public string SystemRoot => systemRoot;

    /// <summary>Gets the programs that install files and change units.</summary>
    public SshListenerPrograms Files { get; } = new(observer, privileged, SshListenerPrograms.DefaultLimit);

    /// <summary>Reports whether the host has a file, a device, or a program.</summary>
    public bool Exists(string path) => File.Exists(Path.Join(systemRoot, path));

    /// <summary>Checks that the host has the programs that a step needs.</summary>
    /// <exception cref="InvalidOperationException">One is missing.</exception>
    public void Require(params IEnumerable<string> programs)
    {
        if (programs.FirstOrDefault(program => !Exists(program)) is { } missing)
        {
            throw new InvalidOperationException($"Install {missing} first. The syspackages tool can install the package that has it.");
        }
    }

    /// <summary>Runs a program as the account and returns what it prints.</summary>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program failed.</exception>
    public async Task<string> Read(string action, string[] command, CancellationToken cancellationToken) =>
        Output(action, await observer.Run(HostProgram.StartInfo(command[0], command[1..]), null, cancellationToken).ConfigureAwait(false));

    /// <summary>Runs a program as root and returns how it ended.</summary>
    public async Task<ProcessOutput> Ask(string[] command, CancellationToken cancellationToken) =>
        await privileged.Run(HostProgram.StartInfo(command[0], command[1..]), null, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Runs a program as root to its end or its time limit, and returns what it prints. A cancellation takes effect before the next one, because the
    /// account may not be able to stop it.
    /// </summary>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run before it starts.</param>
    /// <exception cref="InvalidOperationException">The program failed.</exception>
    /// <exception cref="TimeoutException">The program exceeded the limit.</exception>
    public async Task<string> Run(string action, string[] command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using CancellationTokenSource limit = new(Limit);
        try
        {
            return Output(action, await Ask(command, limit.Token).ConfigureAwait(false));
        }
        catch (Exception exception) when (limit.IsCancellationRequested && exception is OperationCanceledException or AggregateException)
        {
            throw new TimeoutException($"{action} did not finish within {Limit.TotalMinutes} minutes.", exception);
        }
    }

    /// <summary>Checks that a block device holds nothing that a program knows, because what comes next overwrites it.</summary>
    /// <param name="device">The device.</param>
    /// <param name="cancellationToken">Cancels the check before it starts.</param>
    /// <exception cref="InvalidOperationException">The device has a signature, or it cannot be read.</exception>
    public async Task RequireBlank(string device, CancellationToken cancellationToken)
    {
        // WHY: Without --all the program only lists what it finds, and --no-act makes sure of it.
        var found = await Run($"The search for a signature on {device}", [Signatures, "--no-act", "--noheadings", "--output", "TYPE", "--", device], cancellationToken)
            .ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(found))
        {
            throw new InvalidOperationException($"{device} carries a signature ({UntrustedText.Shown(found)}), so it may hold data. Nothing was written to it.");
        }
    }

    private static string Output(string action, ProcessOutput output) => output.ExitCode == 0
        ? output.StandardOutput
        : throw new InvalidOperationException($"{action} failed with exit code {output.ExitCode}. {UntrustedText.Shown(output.StandardError)}".TrimEnd());
}
