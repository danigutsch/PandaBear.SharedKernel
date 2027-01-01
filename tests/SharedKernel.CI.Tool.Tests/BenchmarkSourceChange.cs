namespace SharedKernel.CI.Tool.Tests;

/// <summary>Makes the named change to the benchmark source of a repository.</summary>
internal static class BenchmarkSourceChange
{
    /// <summary>The path of the benchmark source.</summary>
    public const string Source = "benchmarks/Probe.Benchmarks/Probe.cs";

    private const string AdditionalSource = "benchmarks/Probe.Benchmarks/Additional.cs";

    /// <summary>Changes the files of the repository.</summary>
    /// <param name="change">The name of the change; an unknown name edits the benchmark source.</param>
    /// <param name="repository">The repository to change.</param>
    /// <param name="ct">Cancels the change.</param>
    public static async Task Apply(string change, RepositoryTestScope repository, CancellationToken ct)
    {
        var benchmark = Path.Combine(repository.Root, Source);
        switch (change)
        {
            case "add":
                repository.WriteFile(AdditionalSource, "added");
                break;
            case "remove":
                File.Delete(benchmark);
                break;
            case "rename":
                File.Move(benchmark, Path.Combine(repository.Root, AdditionalSource));
                break;
            case "mode":
                await RealProcess.Run("git", ["update-index", "--chmod=+x", "--", Source], repository.Root, ct);
                break;
            default:
                repository.WriteFile(Source, "after");
                break;
        }

        if (change == "mixed")
        {
            repository.WriteFile("src/Core/Probe.cs", "after");
        }

        if (change == "build-input")
        {
            repository.WriteFile("Directory.Build.props", "<Project />");
        }
    }
}
