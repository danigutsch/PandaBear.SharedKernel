using System.Globalization;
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

    /// <summary>The longest answer to a question, in characters.</summary>
    private const int MaxAnswer = 1024 * 1024;

    /// <summary>How long a program of root may run. The download of an image takes the longest.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    /// <summary>Gets how long an answer may take. The first question can also wait until the user has typed a password.</summary>
    public TimeSpan QuestionLimit { get; init; } = TimeSpan.FromMinutes(5);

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

    /// <summary>
    /// Asks a question that root answers, or the guest through root, and returns how the program ended. The answer is limited in time and in size.
    /// </summary>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program could not start.</exception>
    /// <exception cref="TimeoutException">There is no answer in time, or it is too long to use.</exception>
    public async Task<ProcessOutput> Ask(string[] command, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(QuestionLimit);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        ProcessOutput output;
        try
        {
            output = await privileged.Run(HostProgram.StartInfo(command[0], command[1..]), null, either.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsNoAnswer(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException(string.Create(
                CultureInfo.InvariantCulture, $"{command[0]} gave no answer that can be used within {QuestionLimit.TotalSeconds:0.###} seconds."), exception);
        }

        return Math.Max(output.StandardOutput.Length, output.StandardError.Length) <= MaxAnswer
            ? output
            : throw new TimeoutException($"{command[0]} gave no answer that can be used: more than 1 MiB.");
    }

    /// <summary>Asks a question like <see cref="Ask"/> and returns the answer of a program that must succeed.</summary>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program failed.</exception>
    /// <exception cref="TimeoutException">There is no answer in time, or it is too long to use.</exception>
    public async Task<string> Answer(string action, string[] command, CancellationToken cancellationToken) =>
        Output(action, await Ask(command, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Runs a program that changes the host as root to its end or its time limit. A cancellation takes effect before the next one, because the
    /// account may not be able to stop it.
    /// </summary>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run before it starts.</param>
    /// <exception cref="InvalidOperationException">The program failed.</exception>
    /// <exception cref="TimeoutException">The program exceeded the limit.</exception>
    public async Task Run(string action, string[] command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using CancellationTokenSource limit = new(Limit);
        try
        {
            _ = Output(action, await privileged.Run(HostProgram.StartInfo(command[0], command[1..]), null, limit.Token).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is OperationCanceledException or AggregateException)
        {
            // WHY: The runner reports a program of root that it cannot end as an AggregateException.
            throw new TimeoutException($"{action} did not finish within {Limit.TotalMinutes} minutes, or printed too much.", exception);
        }
    }

    /// <summary>Checks that a block device holds nothing that a program knows, because what comes next overwrites it.</summary>
    /// <param name="device">The device.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">The device has a signature, or it cannot be read.</exception>
    public async Task RequireBlank(string device, CancellationToken cancellationToken)
    {
        // WHY: Without --all the program only lists what it finds, and --no-act makes sure of it.
        var found = await Answer($"The search for a signature on {device}", [Signatures, "--no-act", "--noheadings", "--output", "TYPE", "--", device], cancellationToken)
            .ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(found))
        {
            throw new InvalidOperationException($"{device} carries a signature ({UntrustedText.Shown(found)}), so it may hold data. Nothing was written to it.");
        }
    }

    // WHY: A runner with limits reports an answer that is too long, or that never ends, with a message about the process.
    private static bool IsNoAnswer(Exception exception) => exception is OperationCanceledException or AggregateException or TimeoutException
        || (exception is InvalidOperationException && exception.Message.StartsWith("The process ", StringComparison.Ordinal));

    private static string Output(string action, ProcessOutput output) => output.ExitCode == 0
        ? output.StandardOutput
        : throw new InvalidOperationException($"{action} failed with exit code {output.ExitCode}. {UntrustedText.Shown(output.StandardError)}".TrimEnd());
}
