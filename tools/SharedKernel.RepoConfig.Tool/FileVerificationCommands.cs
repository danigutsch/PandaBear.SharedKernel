using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that check the content of tracked files.</summary>
internal static class FileVerificationCommands
{
    /// <summary>Creates <c>verify-text-encoding</c>.</summary>
    public static Command CreateVerifyTextEncodingCommand(RootOption root)
    {
        Command command = new("verify-text-encoding", "Verify that text files in the Git index are valid UTF-8 without NUL bytes.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyTextEncoding(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-json</c>.</summary>
    public static Command CreateVerifyJsonCommand(RootOption root)
    {
        Command command = new("verify-json", "Verify that the working-tree content of every JSON file in the Git index is UTF-8 JSON. Comments and trailing commas are allowed.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyJson(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-line-endings</c>.</summary>
    public static Command CreateVerifyLineEndingsCommand(RootOption root)
    {
        Command command = new("verify-line-endings", "Verify that files in the Git index and the working tree use the line endings that their eol attribute requires.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyLineEndings(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-links</c>.</summary>
    public static Command CreateVerifyLinksCommand(RootOption root)
    {
        Argument<string[]> paths = new("path")
        {
            Description = "Markdown or text files, or directories of Markdown files, to scan instead of the configured include patterns. Relative to the root.",
            Arity = ArgumentArity.ZeroOrMore,
        };
        Command command = new("verify-links", "Verify local links, Markdown anchors, and issue references in documentation files.") { paths, root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await VerifyLinks(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(paths) ?? [],
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-references</c>.</summary>
    public static Command CreateVerifyReferencesCommand(RootOption root)
    {
        Command command = new("verify-references", "Verify that the tracked text files that the references section of .config/sharedkernel-repo.json selects reference no issue or pull request.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyReferences(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-gherkin</c>.</summary>
    public static Command CreateVerifyGherkinCommand(RootOption root)
    {
        Argument<string[]> paths = new("path")
        {
            Arity = ArgumentArity.ZeroOrMore,
            Description = "Tracked feature files or directories to check instead of the configured include patterns. Relative to the root.",
        };
        Command command = new("verify-gherkin", "Verify tracked Gherkin feature files against the gherkin rules in .config/sharedkernel-repo.json.") { paths, root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await VerifyGherkin(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(paths) ?? [],
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Verifies the encoding of repository text files and returns 0 when valid, otherwise reports issues and returns 1.</summary>
    private static async Task<int> VerifyTextEncoding(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await TextEncodingVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Repository text encoding is valid.", "Repository text encoding verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>Verifies that repository JSON files are valid and returns 0 when they are, otherwise reports issues and returns 1.</summary>
    private static async Task<int> VerifyJson(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await JsonVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Repository JSON is valid.", "Repository JSON verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>Verifies that repository line endings match their attributes and returns 0 when they do, otherwise reports issues and returns 1.</summary>
    private static async Task<int> VerifyLineEndings(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await LineEndingVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Repository line endings match their attributes.", "Repository line-ending verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies the links in the documentation files that the <c>links</c> section of the consumer configuration
    /// selects, or in <paramref name="paths"/> when any are given.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration has no links section.</exception>
    private static async Task<int> VerifyLinks(string rootPath, IReadOnlyList<string> paths, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var (fileCount, issues) = await LinkVerifier.Verify(rootPath, paths, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, string.Create(CultureInfo.InvariantCulture, $"Link validation passed for {fileCount} documentation files."), "Link validation failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that the tracked text files that the <c>references</c> section of the consumer configuration selects
    /// reference no issue or pull request.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration has no references section.</exception>
    private static async Task<int> VerifyReferences(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var (fileCount, issues) = await ReferenceVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, string.Create(CultureInfo.InvariantCulture, $"Reference validation passed for {fileCount} tracked text files."), "Reference validation failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies the feature files that the <c>gherkin</c> section of the consumer configuration selects, or the tracked
    /// feature files that <paramref name="paths"/> name, against its rules.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration has no gherkin section.</exception>
    private static async Task<int> VerifyGherkin(string rootPath, IReadOnlyList<string> paths, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await GherkinVerifier.Verify(rootPath, paths, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Repository Gherkin files are valid.", "Repository Gherkin verification failed:", output, error, ct).ConfigureAwait(false);
    }
}
