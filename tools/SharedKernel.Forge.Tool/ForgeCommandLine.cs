using System.CommandLine;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tool;

/// <summary>Builds the <c>forge</c> command tree over what the commands take from the machine, so that tests can replace it.</summary>
internal sealed class ForgeCommandLine
{
    /// <summary>Gets the user agent of every request: <c>sharedkernel-forge/&lt;version&gt;</c>.</summary>
    public static ProductInfoHeaderValue UserAgent { get; } = new(
        "sharedkernel-forge",
        typeof(ForgeCommandLine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0");

    /// <summary>Gets what creates the HTTP handler of one command, which disposes it. The default uses no cookies and no automatic redirects, so the token never reaches another address.</summary>
    public Func<HttpMessageHandler> CreateHandler { get; init; } = static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false };

    /// <summary>Gets what reads an environment variable, such as <c>FORGEJO_TOKEN</c>, or returns <see langword="null"/>.</summary>
    public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Gets the clock that tells the time of each reported line.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Gets what starts this tool again with the given arguments in a session of its own, in the given directory, and returns a process id.</summary>
    public Func<IReadOnlyList<string>, string, int> StartDetached { get; init; } = static (arguments, workingDirectory) =>
        DetachedProcess.Start(CurrentProgram.Command("SharedKernel.Forge.Tool").Concat(arguments), workingDirectory);

    /// <summary>Gets what runs one short <c>git</c> call with the given standard input, such as the question for a credential.</summary>
    public Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> AskGit { get; init; } = GitQuery.Run;

    /// <summary>Gets the standard input, or <see langword="null"/> when it is a terminal, which would show a password.</summary>
    public TextReader? Input { get; init; } = Console.IsInputRedirected ? Console.In : null;

    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that <c>--root</c> defaults to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workingDirectory"/> is <see langword="null"/>.</exception>
    public RootCommand Create(string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        var root = new RootCommand("Lands the pull requests of a Forgejo repository as a merge train, and views, submits, restacks and lands stacks of pull requests with one round of checks. Also creates the accounts of coding agents. Every command previews unless --force is given.");
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(TrainCommand.Create(workingDirectory, this));
        root.Subcommands.Add(StackCommands.Create(workingDirectory, this));
        root.Subcommands.Add(AccountCommands.Create(this));
        return root;
    }
}
