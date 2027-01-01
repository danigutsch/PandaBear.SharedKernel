using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Secrets.Review;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the terminal browser and repository verification commands.</summary>
internal static class RepositoryInspectionCommands
{
    /// <summary>Creates the terminal browser command.</summary>
    public static Command Browse(RootOption rootOption, FileOption identityOption, SecretsCommandLine environment)
    {
        var browse = new Command("browse", "Review encrypted files and their creation rules in a terminal. Redirect output for the metadata report.") { rootOption, identityOption };
        CommandExecution.SetRootAction(browse, rootOption, environment, async (parseResult, repository, ct) => await SecretsBrowser.Run(
            repository, environment.IsTerminal(), parseResult.InvocationConfiguration.Output,
            async (file, ct) => await BrowserEdit.Open(repository, file, CommandExecution.OptionalIdentity(parseResult, identityOption, environment), environment.GetEnvironmentVariable, Path.Combine(AppContext.BaseDirectory, "SharedKernel.Secrets.Tool.dll"), ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return browse;
    }

    /// <summary>Creates the repository rule verification command.</summary>
    public static Command Verify(RootOption rootOption, SecretsCommandLine environment)
    {
        var allowUnverified = new Option<bool>("--allow-unverified-files")
        {
            Description = "RISK: do not fail because some *.sops.* files match no creation rule. Those files are listed but nobody checks who can read them.",
        };
        var baseOption = new Option<string>("--base")
        {
            Description = "A git revision (such as origin/main). A label whose enc is new or different from that revision's is reported as 'changed: needs review', because only someone holding the data key can legitimately change it.",
            HelpName = "rev",
        };
        var allowChanged = new Option<bool>("--allow-changed-recipients")
        {
            Description = "RISK: do not fail because a label's enc changed since --base. A forged label looks exactly like this; review the changes instead.",
        };
        var verify = new Command("verify", "Check that every SOPS-encrypted file is consistent with the recipients of its creation rule, with nothing in clear. Proves labels and structure, not who can decrypt. Fails when nothing is verified, an entry cannot be judged, or a file matches no rule.")
        {
            rootOption,
            allowUnverified,
            baseOption,
            allowChanged,
        };
        CommandExecution.SetRootAction(verify, rootOption, environment, async (parseResult, repository, ct) => await repository.Verify(
            new VerifySettings
            {
                AllowUnverifiedFiles = parseResult.GetValue(allowUnverified),
                BaseRevision = parseResult.GetValue(baseOption),
                AllowChangedRecipients = parseResult.GetValue(allowChanged),
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            ct).ConfigureAwait(false));
        return verify;
    }
}
