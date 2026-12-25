using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Answers the Git commands of <c>select</c> and reads the plan files it writes.</summary>
internal static class SelectionTestFiles
{
    /// <summary>
    /// Answers <c>git diff</c> with <paramref name="diff"/>, <c>git ls-files</c> with <paramref name="files"/>, <c>git rev-parse</c> with
    /// <c>fixture</c>, and <c>git show</c> with <paramref name="show"/>, or with a failure when it is <see langword="null"/>.
    /// </summary>
    public static Func<string, string[], CancellationToken, Task<string>> Git(string diff, string files = "", string? show = null) =>
        (_, arguments, _) => Task.FromResult(arguments[0] switch
        {
            "diff" => diff,
            "ls-files" => files,
            "rev-parse" => "fixture",
            "show" => show ?? throw new InvalidOperationException("Command failed (128): git show"),
            _ => string.Empty,
        });

    /// <summary>The <c>Directory.Packages.props</c> that <see cref="PackageVersionRepository"/> writes.</summary>
    public const string PackageVersions = """<Project><ItemGroup><PackageVersion Include="Shouldly" Version="5.0.0" /></ItemGroup></Project>""";

    /// <summary>Creates a repository with <see cref="PackageVersions"/>, a second test project, and a lock file beside each test project.</summary>
    public static RepositoryTestScope PackageVersionRepository()
    {
        var repository = new RepositoryTestScope();
        repository.AddTestProject("tests/Unrelated.Tests/Unrelated.Tests.csproj");
        repository.WriteFile("Directory.Packages.props", PackageVersions);
        repository.WriteFile("tests/Core.Tests/packages.lock.json", "{}");
        repository.WriteFile("tests/Unrelated.Tests/packages.lock.json", "{}");
        return repository;
    }

    /// <summary>Answers the comparison with a change of <paramref name="path"/> and runs every other Git command in the checkout.</summary>
    public static Func<string, string[], string, CancellationToken, Task<string>> CheckoutGit(string path) =>
        async (fileName, arguments, directory, ct) => arguments[0] switch
        {
            "merge-base" => string.Empty,
            "diff" => path + "\0",
            _ => await RealProcess.Run(fileName, arguments, directory, ct),
        };

    /// <summary>Deserializes the <c>selection.json</c> plan in the <paramref name="selection"/> directory.</summary>
    public static async Task<SelectionPlan> ReadPlan(string selection, CancellationToken ct) =>
        await SelectionPlanFile.Read(selection, ct);

    /// <summary>Returns the projects that a filter in the plan directory lists.</summary>
    public static async Task<string[]> Projects(string selection, string filter, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(selection, filter + ".slnf"), ct));
        return [.. document.RootElement.GetProperty("solution").GetProperty("projects").EnumerateArray().Select(static project => project.GetString()!)];
    }

    /// <summary>
    /// Selects with <paramref name="slices"/> as the configured slices into a directory named <paramref name="name"/> under the root and returns
    /// what <c>select</c> printed, its plan, the filter of the <c>hosted</c> slice and the build filter, and its GitHub output.
    /// </summary>
    public static async Task<string[]> SelectedFiles(
        RepositoryTestScope repository, ProcessLog processes, string slices, string name, string baseRevision, CancellationToken ct)
    {
        repository.Configure(slices);
        var selection = Path.Combine(repository.Root, name);
        var githubOutput = Path.Combine(repository.Root, name + ".txt");
        var result = await RepositoryToolInvocation.Run(
            repository.Root, ["select", "--base", baseRevision, "--selection", selection, "--github-output", githubOutput], processes.Run, ct);
        result.ShouldSucceed();
        return
        [
            result.Output,
            await File.ReadAllTextAsync(Path.Combine(selection, "selection.json"), ct),
            await File.ReadAllTextAsync(Path.Combine(selection, "hosted.slnf"), ct),
            await File.ReadAllTextAsync(Path.Combine(selection, "build.slnf"), ct),
            await File.ReadAllTextAsync(githubOutput, ct),
        ];
    }

    /// <summary>Returns the selected test projects of a slice.</summary>
    public static string[] Tests(SelectionPlan selection, string slice) =>
        [.. selection.Slices.Single(candidate => candidate.Name == slice).Tests.Select(static test => test.Project)];
}
