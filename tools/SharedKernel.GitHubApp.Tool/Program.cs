using System.CommandLine;
using System.Net.Http.Headers;
using SharedKernel.GitHub;
using SharedKernel.GitHubApp.Tool;

return await GitHubAppCommandLine
    .Create(new GitHubAppEnvironment(
        Environment.CurrentDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        static () => GitHubApiClient.Create(new SocketsHttpHandler { AllowAutoRedirect = false }, new ProductInfoHeaderValue("sharedkernel-github-app", "1.0"), null),
        TimeProvider.System))
    .Parse(args)
    // WHY: A canceled add-commit removes its worktree and a canceled verify-live its branch, which can take longer than the default of two seconds.
    .InvokeAsync(new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromSeconds(30) })
    .ConfigureAwait(false);
