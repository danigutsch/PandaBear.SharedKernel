using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.IO;
using SharedKernel.InputNormalization;
using SharedKernel.Packages.Review;
using SharedKernel.Processes;

namespace SharedKernel.Packages.Tool;

/// <summary>Builds the <c>syspackages</c> command tree.</summary>
internal static class PackagesCommandLine
{
    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="executables">Finds a program by name and returns its absolute path.</param>
    /// <param name="runner">Runs the package tools.</param>
    /// <param name="createUpdateSources">Creates the network sources for <c>updates</c>; the real ones when <see langword="null"/>. Called only after <c>--allow-network</c>.</param>
    /// <param name="reviewTerminal">The terminal for <c>review</c>; the current process terminal when <see langword="null"/>.</param>
    /// <param name="installer">Runs the installing programs for <c>apply</c>; without a time limit when <see langword="null"/>.</param>
    /// <param name="homeDirectory">The directory that installers and mise start in and that <c>externals</c> installs below; the user's home when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static RootCommand Create(
        string workingDirectory,
        IExecutableResolver executables,
        IProcessRunner runner,
        Func<UpdateSources>? createUpdateSources = null,
        PackageReviewTerminal? reviewTerminal = null,
        IProcessRunner? installer = null,
        string? homeDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(runner);

        var host = new PackageHost(executables, runner, installer ?? new SystemProcessRunner(), homeDirectory ?? UserProfile());
        return Create(workingDirectory, host, createUpdateSources ?? UpdateSources.CreateDefault, reviewTerminal ?? PackageReviewTerminal.Console);
    }

    /// <summary>Creates the root command for <paramref name="host"/>.</summary>
    /// <param name="workingDirectory">The directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The programs, the home directory, and the downloads of the host.</param>
    /// <param name="updateSources">Creates the network sources for <c>updates</c>. Called only after <c>--allow-network</c>.</param>
    /// <param name="reviewTerminal">The terminal for <c>review</c>.</param>
    public static RootCommand Create(string workingDirectory, PackageHost host, Func<UpdateSources> updateSources, PackageReviewTerminal reviewTerminal)
    {
        var root = new RootCommand("Compares the packages that .config/sharedkernel-packages.json declares per package manager with the installed packages, prepares their sources and package managers, and refuses a package with more than one owner. Installs the pinned release assets that .config/sharedkernel-externals.json declares.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(PlanCommand.Create(workingDirectory, host));
        root.Subcommands.Add(ApplyCommand.Create(workingDirectory, host));
        root.Subcommands.Add(ExternalsCommand.Create(workingDirectory, host));
        root.Subcommands.Add(UpdatesCommand.Create(workingDirectory, host, updateSources));
        root.Subcommands.Add(PackageReviewCommand.Create(workingDirectory, host, updateSources, reviewTerminal));
        return root;
    }

    private static string? UserProfile() =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } home ? home : null;

    /// <summary>Returns the root with its links resolved, once for all reads of a run, so all of them see the same repository.</summary>
    /// <exception cref="DirectoryNotFoundException">The root is not an existing directory.</exception>
    /// <exception cref="IOException">The path of the root holds too many links.</exception>
    public static string Root(RootOption option, ParseResult parseResult) => FilePaths.ResolveLinks(option.GetExistingDirectory(parseResult));

    /// <summary>Runs <paramref name="action"/> and prints the message of a configuration, file or platform error instead of failing.</summary>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, TextWriter, Task<int>> action)
    {
        var error = parseResult.InvocationConfiguration.Error;
        try
        {
            return await action(parseResult.InvocationConfiguration.Output, error).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // WHY: A canceled run can fail too, for example when sudo keeps its credentials, and its canceled token would drop the message.
            foreach (var line in ControlCharacters.EscapeLines(exception.Message))
            {
                await error.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }

            return PackageExitCodes.Failure;
        }
    }
}
