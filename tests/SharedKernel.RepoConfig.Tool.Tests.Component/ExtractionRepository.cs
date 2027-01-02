namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Creates a committed repository with the clusters Library and Apps, a test project of Apps, and one that follows no project.</summary>
internal static class ExtractionRepository
{
    /// <summary>Creates the repository.</summary>
    public static async Task<TemporaryGitRepository> Create(CancellationToken ct)
    {
        var repository = new TemporaryGitRepository();
        try
        {
            await repository.Initialize(ct);
            foreach (var project in (string[])["src/Library", "tools/App", "tests/App.Tests", "tests/Host"])
            {
                repository.WriteText($"{project}/{Path.GetFileName(project)}.csproj", "<Project />\n");
            }

            repository.WriteText("LICENSE", "License\n");
            repository.WriteText(".config/code-metrics/allowances/tools/App/App.csproj/net11.0.json", "[]\n");
            repository.WriteText(".config/code-metrics/allowances/src/Library/Library.csproj/net11.0.json", "[]\n");
            repository.WriteText(
                "docs/architecture/generated-diagrams.json",
                """
                {
                  "docsPath": "docs/architecture",
                  "generatorName": "test",
                  "blocks": [
                    {
                      "name": "clusters",
                      "targetPath": "README.md",
                      "kind": "project-clusters",
                      "sourcePaths": ["src", "tools"],
                      "clusters": [
                        { "name": "Library", "scope": "Libraries", "projects": ["Library"], "dependsOn": [] },
                        { "name": "Apps", "scope": "Applications", "projects": ["App"], "dependsOn": ["Library"] }
                      ]
                    }
                  ]
                }
                """);
            await repository.Stage(".", ct);
            var commit = await repository.RunGit(["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "Add projects"], ct);
            commit.ExitCode.ShouldBe(0);
            return repository;
        }
        catch
        {
            repository.Dispose();
            throw;
        }
    }
}
