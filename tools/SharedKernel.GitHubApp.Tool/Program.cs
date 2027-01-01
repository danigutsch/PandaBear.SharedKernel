using SharedKernel.CommandLine;
using SharedKernel.GitHubApp.Tool;

return await new GitHubAppCommandLine()
    .Create()
    .Parse(args)
    .InvokeUntilTerminated(GitHubAppCommandLine.Invocation(), CancellationToken.None)
    .ConfigureAwait(false);
