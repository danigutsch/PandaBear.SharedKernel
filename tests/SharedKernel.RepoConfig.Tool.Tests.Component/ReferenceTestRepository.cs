namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Creates repositories and configurations, and runs the tool in-process, for the reference verification tests.</summary>
internal static class ReferenceTestRepository
{
    /// <summary>Returns a configuration whose <c>references</c> section has the given include and exclude values.</summary>
    public static string Configuration(string include = """["*"]""", string exclude = "[]") =>
        $$"""
        {
          "version": 1,
          "references": {
            "include": {{include}},
            "exclude": {{exclude}}
          }
        }
        """;

    /// <summary>Creates a Git repository that holds the configuration and stages each file.</summary>
    public static async Task<TemporaryGitRepository> Create(IReadOnlyDictionary<string, string> files, string configuration, CancellationToken ct)
    {
        var repository = new TemporaryGitRepository();
        try
        {
            await repository.Initialize(ct);
            repository.WriteText(".config/sharedkernel-repo.json", configuration);
            await repository.Stage(".config/sharedkernel-repo.json", ct);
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

    /// <summary>Runs <c>verify-references</c> in-process against the repository and returns its exit code, output, and error.</summary>
    public static async Task<TemporaryGitRepository.CommandResult> Verify(TemporaryGitRepository repository, CancellationToken ct)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await RepoConfigToolRunner.Run(
            ["verify-references", "--root", repository.RootPath],
            output,
            error,
            repository.RootPath,
            ct);
        return new TemporaryGitRepository.CommandResult(
            exitCode,
            output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal),
            error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
