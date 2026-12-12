namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Builds a small repository for testing taxonomy declarations against tracked files.</summary>
internal static class TestTaxonomyTestRepository
{
    private const string ProjectPolicyPath = ".config/test-taxonomy-project.json";

    /// <summary>A suite with an explicit SUT and test type.</summary>
    public const string CanonicalSuite = """
        {
          "path": "tests/Widget.Tests.Unit/Widget.Tests.Unit.csproj",
          "register": "tests/SEAMS.md",
          "seams": [
            {
              "sut": "src/Widget/Widget.csproj",
              "type": "Unit",
              "dependency": "in-process",
              "capabilities": ["example"],
              "lane": "fast"
            }
          ]
        }
        """;

    /// <summary>Declares a suite in the project <paramref name="projectName"/>.</summary>
    /// <param name="projectName">The test project name.</param>
    /// <param name="sharedExecutableReason">Why its seams share one executable, or <see langword="null"/> to leave the property out.</param>
    /// <param name="seams">The SUT and test type of each seam, such as <c>Widget:Unit</c>, in declaration order.</param>
    public static string Suite(string projectName, string? sharedExecutableReason, string seams)
    {
        var declarations = seams.Split(' ').Select(static seam => seam.Split(':')).Select(static seam => $$"""
            { "sut": "src/{{seam[0]}}/{{seam[0]}}.csproj", "type": "{{seam[1]}}", "dependency": "in-process", "capabilities": ["example"], "lane": "fast" }
            """);
        var reason = sharedExecutableReason is null ? string.Empty : $"\"sharedExecutableReason\": \"{sharedExecutableReason}\",";
        return $$"""
            {
              "path": "tests/{{projectName}}/{{projectName}}.csproj",
              "register": "tests/SEAMS.md",
              {{reason}}
              "seams": [{{string.Join(", ", declarations)}}]
            }
            """;
    }

    /// <summary>Stages the optional policy used by the Project-aware check.</summary>
    public static async Task StageProjectPolicy(TemporaryGitRepository repository, string policy, CancellationToken ct)
    {
        repository.WriteText(ProjectPolicyPath, policy);
        await repository.Stage(ProjectPolicyPath, ct);
    }

    /// <summary>Adds the supplied repository's issue 27 to the synthetic Project command policy.</summary>
    public static string PolicyWithAdditionalIssue(string policy, string repository) =>
        policy.Replace(
            "\"number\": 27 }]",
            $$"""
            "number": 27 }, { "repository": "{{repository}}", "number": 27 }]
            """,
            StringComparison.Ordinal);

    /// <summary>Creates a repository and stages its production project, test project and seam register.</summary>
    public static async Task<TemporaryGitRepository> Create(
        string suite,
        CancellationToken ct,
        string projectName = "Widget.Tests.Unit")
    {
        var repository = new TemporaryGitRepository();
        try
        {
            await repository.Initialize(ct);
            Dictionary<string, string> files = new(StringComparer.Ordinal)
            {
                [".config/test-taxonomy.json"] = $$"""
                    {
                      "version": 1,
                      "sutRoots": ["src"],
                      "testRoots": ["tests"],
                      "suts": [
                        {"path": "src/Widget/Widget.csproj", "directOwner": "Widget", "requiredTypes": ["Unit"]},
                        {"path": "src/Gadget/Gadget.csproj", "directOwner": "Gadget", "requiredTypes": []}
                      ],
                      "suites": [{{suite}}],
                      "supportProjects": []
                    }
                    """,
                ["src/Widget/Widget.csproj"] = "<Project />",
                ["src/Gadget/Gadget.csproj"] = "<Project />",
                [$"tests/{projectName}/{projectName}.csproj"] = "<Project />",
                ["tests/SEAMS.md"] = "# Test seam register",
            };
            foreach (var (path, content) in files)
            {
                repository.WriteText(path, content);
                await repository.Stage(path, ct);
            }

            return repository;
        }
        catch
        {
            repository.Dispose();
            throw;
        }
    }
}
