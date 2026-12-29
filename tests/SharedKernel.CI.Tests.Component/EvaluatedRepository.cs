using SharedKernel.Processes;

namespace SharedKernel.CI.Tests.Component;

/// <summary>A temporary repository of SDK projects that the MSBuild of the SDK can evaluate: a library and a test project whose own file references the test package.</summary>
internal sealed class EvaluatedRepository : IDisposable
{
    /// <summary>The solution.</summary>
    public const string Solution = "SharedKernel.slnx";

    /// <summary>The library.</summary>
    public const string Library = "src/Library/Library.csproj";

    /// <summary>The test project whose own file references the test package.</summary>
    public const string OwnTests = "tests/Own.Tests/Own.Tests.csproj";

    /// <summary>An item group that references the test package.</summary>
    public const string RunnerReference = """<ItemGroup><PackageReference Include="xunit.v3.mtp-v2" /></ItemGroup>""";

    private readonly RepositoryTestScope scope = new();

    /// <summary>Creates the repository.</summary>
    public EvaluatedRepository()
    {
        // WHY: MSBuild rejects the abbreviated project files that the scope writes for tests that fake it.
        File.Delete(Path.Combine(Root, Solution));
        AddSdkProject(Library);
        AddSdkProject(OwnTests, RunnerReference);
    }

    /// <summary>Gets the repository root.</summary>
    public string Root => scope.Root;

    /// <summary>Gets the directory that <see cref="SelectEverything"/> writes the plan to.</summary>
    public string PlanDirectory => Path.Combine(Root, "plan");

    /// <summary>Adds a project of <c>Microsoft.NET.Sdk</c> with <paramref name="content"/> to the solution.</summary>
    public void AddSdkProject(string path, string content = "") => scope.AddProject(
        path, """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>""" + content + "</Project>");

    /// <summary>Adds a project whose whole file is <paramref name="content"/> to the solution.</summary>
    public void AddProject(string path, string content) => scope.AddProject(path, content);

    /// <summary>Writes an MSBuild file with <paramref name="content"/> in its root element.</summary>
    public void WriteBuildFile(string path, string content) => scope.WriteFile(path, "<Project>" + content + "</Project>");

    /// <summary>Writes a file.</summary>
    public void WriteFile(string path, string content) => scope.WriteFile(path, content);

    /// <summary>Selects without a base and with real processes, so the plan lists every test project of the solution.</summary>
    public async Task<SelectionPlan> SelectEverything() =>
        await new TestSelector(new CiMachine(new SystemProcessRunner(), PathExecutableResolver.Default, TimeProvider.System)).Select(
            Root, PlanDirectory, baseRevision: null, outputs: null, TextWriter.Null, TextWriter.Null, TestContext.Current.CancellationToken);

    /// <summary>Deletes the repository.</summary>
    public void Dispose() => scope.Dispose();
}
