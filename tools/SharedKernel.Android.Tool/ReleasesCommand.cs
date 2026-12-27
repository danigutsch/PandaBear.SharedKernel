using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>releases check</c>.</summary>
internal static class ReleasesCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host)
    {
        RootOption root = new(workingDirectory);
        Option<bool> network = new("--network") { Description = "Also request the published releases from api.github.com and f-droid.org, without an account." };
        Option<bool> allowUnproven = new("--allow-unproven") { Description = "Accept sources that did not answer, when at least one other source passed. Without it they give exit code 2. Needs --network." };
        Option<bool> details = new("--details") { Description = "Name the apps and their tags in the report." };
        Option<int?> window = new("--window") { Description = "The number of published releases to read for an app without a window of its own, from 1 to 100. Replaces the configured one.", HelpName = "number" };
        Command check = new("check", "Compare recorded release lists with their pins. Reads the policy from standard input and downloads no app.") { root, network, allowUnproven, details, window };
        check.Validators.Add(result =>
        {
            if (result.GetValue(allowUnproven) && !result.GetValue(network))
            {
                result.AddError("--allow-unproven needs --network.");
            }
        });
        PhoneCommandLine.SetAction(check, async (parseResult, output, cancellationToken) =>
        {
            var configuration = await PhoneConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
            var policy = await PhoneCommandLine.ReadInput("-", workingDirectory, host, ReleaseCheck.MaxBytes, cancellationToken).ConfigureAwait(false);
            var settings = parseResult.GetValue(window) is { } own ? configuration.Releases.WithWindow(own) : configuration.Releases;
            var releases = ReleaseCheck.Create(policy, settings, parseResult.GetValue(details));
            using var client = parseResult.GetValue(network) ? host.CreateHttpClient() : null;
            var result = await releases.Run(client, output, cancellationToken).ConfigureAwait(false);
            return result switch
            {
                { UnprovenCount: > 0 } when !parseResult.GetValue(allowUnproven) => ToolExitCodes.NoResult,
                { UnacknowledgedCount: > 0 } => ToolExitCodes.NoResult,
                { FailureCount: > 0 } => ToolExitCodes.Failed,
                { ProvedAnything: false } => ToolExitCodes.NoResult,
                _ => ToolExitCodes.Success,
            };
        });
        return new Command("releases", "The releases that Obtainium would install.") { check };
    }
}
