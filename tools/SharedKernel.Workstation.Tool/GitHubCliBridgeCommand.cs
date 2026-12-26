using System.CommandLine;
using System.CommandLine.Parsing;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation gh-bridge</c> command.</summary>
internal static class GitHubCliBridgeCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        RootOption root = new(workingDirectory);
        Argument<string[]> arguments = new("arguments") { Description = "The arguments of the GitHub CLI, after --." };
        Command command = new("gh-bridge", "Become the declared GitHub CLI with the login that another installation keeps in its keyring.") { root, arguments };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (_, _) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var forwarded = Forwarded(parseResult, parseResult.GetValue(arguments)?.Length ?? 0);
            var configuration = await WorkstationCommandLine.Configuration(
                root.GetExistingDirectory(parseResult), checksAccessOnWindows: true, cancellationToken).ConfigureAwait(false);
            var declaration = WorkstationCommandLine.Required(configuration.GitHubCliBridge, "gitHubCliBridge");
            if (!Path.IsPathFullyQualified(host.Home))
            {
                throw new InvalidOperationException("The account has no home directory.");
            }

            var launch = await new GitHubCliBridge(declaration, host.Observer, host.Home, host.RuntimeDirectory)
                .Prepare(forwarded, cancellationToken).ConfigureAwait(false);
            host.Replace(launch, forwarded.Length);

            // WHY: Only a test returns here, because the replacement either takes the place of this process or throws.
            return ToolExitCodes.Success;
        }).ConfigureAwait(false));
        return command;
    }

    /// <summary>Returns the arguments after the first <c>--</c>, which are the last ones of this process.</summary>
    /// <exception cref="InvalidOperationException">There is no <c>--</c>, or an argument stands before it.</exception>
    private static string[] Forwarded(ParseResult parseResult, int argumentCount)
    {
        var tokens = parseResult.Tokens;
        var separator = tokens.TakeWhile(static token => token.Type != TokenType.DoubleDash).Count();
        string[] forwarded = [.. tokens.Skip(separator + 1).Select(static token => token.Value)];

        // WHY: The replacement forwards the last arguments of this process by their count, so the count must be exact.
        return separator < tokens.Count && forwarded.Length == argumentCount
            ? forwarded
            : throw new InvalidOperationException("Put -- before the arguments of the GitHub CLI.");
    }
}
