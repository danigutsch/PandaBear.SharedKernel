namespace SharedKernel.GitHubApp;

/// <summary>A request to the GitHub API.</summary>
/// <param name="Operation">What the request is for, which names it in a failure message.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path below <c>https://api.github.com/</c>.</param>
/// <param name="Json">The JSON body, or <see langword="null"/> for none.</param>
internal sealed record ApiRequest(string Operation, HttpMethod Method, string Path, string? Json);
