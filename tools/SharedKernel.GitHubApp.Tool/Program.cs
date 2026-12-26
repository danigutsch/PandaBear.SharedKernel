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
    .InvokeAsync(GitHubAppCommandLine.Invocation())
    .ConfigureAwait(false);
