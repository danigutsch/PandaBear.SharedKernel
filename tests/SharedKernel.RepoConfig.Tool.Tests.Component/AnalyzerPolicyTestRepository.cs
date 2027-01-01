namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Creates repositories with an analyzer policy and runs the verify-analyzer-policy command against them.</summary>
internal static class AnalyzerPolicyTestRepository
{
    private const string Policy = """
        {
          "version": 1,
          "analyzerPolicy": {
            "protectedRules": ["SKASPNET002", "SKASPNET003"],
            "sources": ["src/*.cs", "src/*/*.cs", "tests/*.cs"],
            "allowedGeneratedSections": ["*.generated"],
            "analyzerPackages": ["PandaBear.SharedKernel.AspNetCore.Analyzers"],
            "catalogs": [{ "fileName": "ServiceBoundaries.txt", "projects": ["src/*/*.csproj"] }],
            "exclude": [{ "path": "tests/*.cs", "reason": "The analyzer tests name the rules on purpose." }]
          }
        }
        """;

    /// <summary>Creates a Git repository with the analyzer policy that holds and stages the files.</summary>
    public static async Task<TemporaryGitRepository> Create(params (string Path, string Content)[] files) => await CreateWithPolicy(Policy, files);

    /// <summary>Creates a Git repository that protects every rule with the prefix <c>SK</c>.</summary>
    /// <param name="exceptions">The JSON objects of the exceptions.</param>
    /// <param name="files">The files.</param>
    public static async Task<TemporaryGitRepository> CreateProtectingFamily(string exceptions, params (string Path, string Content)[] files) =>
        await CreateWithPolicy(
            $$"""
            {
              "version": 1,
              "analyzerPolicy": {
                "protectedRules": ["SK*"],
                "sources": ["src/*.cs"],
                "exceptions": [{{exceptions}}]
              }
            }
            """,
            files);

    private static async Task<TemporaryGitRepository> CreateWithPolicy(string policy, (string Path, string Content)[] files) =>
        await ReferenceTestRepository.Create(
            files.ToDictionary(static file => file.Path, static file => file.Content, StringComparer.Ordinal),
            policy,
            TestContext.Current.CancellationToken);

    /// <summary>Runs <c>verify-analyzer-policy</c> against the repository.</summary>
    public static async Task<TemporaryGitRepository.CommandResult> Run(TemporaryGitRepository repository) =>
        await repository.RunCommand(["verify-analyzer-policy", "--root", repository.RootPath], TestContext.Current.CancellationToken);
}
