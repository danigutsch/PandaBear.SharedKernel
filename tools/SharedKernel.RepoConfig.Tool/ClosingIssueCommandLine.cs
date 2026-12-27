using System.CommandLine;
using System.Net.Http.Headers;
using SharedKernel.Forge;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;
using SharedKernel.Repositories.Forgejo;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds <c>verify-closing-issue</c>, which requires a pull request to name an open issue that it closes.</summary>
internal static class ClosingIssueCommandLine
{
    /// <summary>Creates <c>verify-closing-issue</c>.</summary>
    public static Command Create(RepoConfigToolEnvironment environment)
    {
        var forge = new ForgeOption("Address of the Forgejo instance, such as https://codeberg.org, that hosts --repository. Its token comes from FORGEJO_TOKEN and is sent only to --repository.", ForgeKind.Forgejo)
        {
            Required = true,
        };
        RepositoryOption repository = new("Repository of the pull request, as owner/name.")
        {
            Required = true,
        };
        Option<string> pullRequest = new("--pull-request")
        {
            Required = true,
            Description = "Number of the pull request.",
            HelpName = "number",
        };
        Option<string> head = new("--head")
        {
            Required = true,
            Description = "Full commit ID that the head of the pull request must have.",
            HelpName = "sha",
        };
        Option<string?> linkedLabel = new("--linked-label")
        {
            Description = "Also accept Refs #n, Ref #n or Part of #n, when no closing reference is usable, for an issue that is closed or has this label.",
            HelpName = "label",
        };
        Option<bool> allowNoReference = new("--allow-no-reference")
        {
            Description = "Pass a pull request that names no issue. A reference that it does write must still be usable.",
        };
        Command command = new("verify-closing-issue", "Verify that a pull request names an open issue that it closes.")
        {
            forge, repository, pullRequest, head, linkedLabel, allowNoReference
        };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await Run(
            environment.ForgejoHandler,
            parseResult.GetRequiredValue(forge).Server,
            parseResult.GetRequiredValue(repository),
            new ClosingIssueRequest(parseResult.GetRequiredValue(pullRequest), parseResult.GetRequiredValue(head), parseResult.GetValue(linkedLabel))
            {
                AllowNoReference = parseResult.GetValue(allowNoReference),
            },
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(
        HttpMessageHandler? handler, Uri server, string repository, ClosingIssueRequest request, TextWriter output, TextWriter error, CancellationToken ct)
    {
        handler ??= new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true, UseCookies = false, UseProxy = false };
        ForgejoPullRequestIssueSource source;
        try
        {
            source = new ForgejoPullRequestIssueSource(handler, server, repository, new ProductInfoHeaderValue("sharedkernel-repo", "1.0"), ForgejoToken.Find(Environment.GetEnvironmentVariable));
        }
        catch
        {
            handler.Dispose();
            throw;
        }

        using (source)
        {
            return await ClosingIssueVerifier.Run(source, request, output, error, ct).ConfigureAwait(false);
        }
    }
}
