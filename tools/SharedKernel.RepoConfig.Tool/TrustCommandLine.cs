using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that check what a repository trusts, publishes and requires of a pull request.</summary>
internal static class TrustCommandLine
{
    /// <summary>Creates <c>verify-closing-issue</c>.</summary>
    internal static Command CreateClosingIssueCommand(RepoConfigToolEnvironment environment) => ClosingIssueCommandLine.Create(environment);

    /// <summary>Creates <c>verify-commit-signatures</c>.</summary>
    internal static Command CreateCommitSignatureCommand(RootOption root)
    {
        Option<string> baseRef = new("--base")
        {
            Required = true,
            Description = "Protected base commit ID or ref containing the authorized SSH signers.",
            HelpName = "ref",
        };
        Option<string> headRef = new("--head")
        {
            Required = true,
            Description = "Actual submitted head commit ID or ref from the forge event.",
            HelpName = "ref",
        };
        Command command = new("verify-commit-signatures", "Verify the SSH signatures of a change against the protected base.") { baseRef, headRef, root };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, _, ct) => await CommitSignatureVerifier.Run(
            root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(baseRef), parseResult.GetRequiredValue(headRef), output, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-publication</c>.</summary>
    internal static Command CreatePublicationGuardCommand(RootOption root)
    {
        Command command = new("verify-publication", "Check a staged publication policy, paths and content.") { root };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await PublicationGuard.Run(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-retired-signer</c>.</summary>
    internal static Command CreateVerifyRetiredSignerCommand()
    {
        const string dateFormat = "yyyyMMdd";
        Option<string> signers = new("--allowed-signers")
        {
            Required = true,
            Description = "Fully qualified path of the OpenSSH allowed signers file to check.",
            HelpName = "path",
        };
        Option<string> publicKey = new("--public-key")
        {
            Required = true,
            Description = "Fully qualified path of the retired Ed25519 or SK-Ed25519 public key.",
            HelpName = "path",
        };
        Option<DateOnly?> lostBefore = new("--lost-before")
        {
            Description = "The key was lost: every grant must end at UTC midnight of this date.",
            HelpName = dateFormat,
            CustomParser = static result =>
            {
                var value = result.Tokens is [var token] ? token.Value : string.Empty;
                if (DateOnly.TryParseExact(value, dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return date;
                }

                result.AddError($"--lost-before must be a date as {dateFormat}: {value}");
                return null;
            },
        };
        Option<bool> compromised = new("--compromised") { Description = "The key was compromised: it must have no grant." };
        Command command = new("verify-retired-signer", "Verify that a lost or compromised SSH signing key is no longer trusted.")
        {
            signers, publicKey, lostBefore, compromised
        };
        command.Validators.Add(result =>
        {
            if ((result.GetResult(lostBefore) is null) == (result.GetResult(compromised) is null))
            {
                result.AddError("Specify exactly one of --lost-before and --compromised.");
            }
        });
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await RetiredSignerVerifier.Run(
            parseResult.GetRequiredValue(signers),
            parseResult.GetRequiredValue(publicKey),
            parseResult.GetValue(lostBefore),
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-signer-labels</c>.</summary>
    internal static Command CreateVerifySignerLabelsCommand()
    {
        Option<string> file = new("--file")
        {
            Required = true,
            Description = "Path of the OpenSSH allowed signers file to check.",
            HelpName = "path",
        };
        Option<string> pattern = new("--pattern")
        {
            Required = true,
            Description = "Expected key comment with {name} once, such as agents@{name}.",
            HelpName = "pattern",
        };
        Option<string?> principalGlob = new("--principal-glob")
        {
            Description = "Check only records with a principal matching this glob (* and ?). Default: every record.",
            HelpName = "glob",
        };
        Command command = new("verify-signer-labels", "Verify that the key comments of an allowed signers file follow a naming pattern.")
        {
            file, pattern, principalGlob
        };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await SignerLabelVerifier.Run(
            parseResult.GetRequiredValue(file),
            parseResult.GetRequiredValue(pattern),
            parseResult.GetValue(principalGlob),
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }
}
