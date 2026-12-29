using static SharedKernel.CI.Tests.Component.EvaluatedRepository;

namespace SharedKernel.CI.Tests.Component;

/// <summary>Guards that selection takes the projects for test projects that MSBuild evaluates as such, with the MSBuild of the SDK.</summary>
public sealed class TestProjectQueryTests : IDisposable
{
    private const string SharedTests = "tests/Shared.Tests/Shared.Tests.csproj";
    private const string TestsProps = "tests/Directory.Build.props";
    private const string TestProperty = "<PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup>";

    private readonly EvaluatedRepository repository = new();

    [Theory]
    [InlineData(TestsProps, RunnerReference)]
    [InlineData(TestsProps, TestProperty)]
    [InlineData("tests/Directory.Build.targets", RunnerReference)]
    [InlineData("Directory.Build.props", """<ItemGroup Condition="$(MSBuildProjectName.EndsWith('.Tests'))"><PackageReference Include="xunit.v3.mtp-v2" /></ItemGroup>""")]
    [InlineData("Directory.Build.targets", """<Choose><When Condition="'$(UsingMicrosoftNETSdk)' == 'true' and $(MSBuildProjectName.EndsWith('.Tests'))"><PropertyGroup><IsTestProject>true</IsTestProject></PropertyGroup></When></Choose>""")]
    public async Task A_shared_build_file_makes_the_projects_that_it_applies_to_test_projects(string path, string content)
    {
        // Arrange
        repository.WriteBuildFile(path, content);
        repository.AddSdkProject(SharedTests);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests, SharedTests]);
    }

    [Theory]
    [InlineData("""<Import Project="$(MSBuildThisFileDirectory)msbuild/*.props" />""")]
    [InlineData("""<Import Project="msbuild/50-tests.props" />""")]
    public async Task A_file_that_the_shared_props_file_imports_makes_the_projects_below_it_test_projects(string import)
    {
        // Arrange
        repository.WriteBuildFile(TestsProps, import);
        repository.WriteBuildFile("tests/msbuild/50-tests.props", RunnerReference);
        repository.AddSdkProject(SharedTests);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests, SharedTests]);
    }

    [SymbolicLinkFact]
    public async Task A_shared_props_file_that_is_a_symbolic_link_counts()
    {
        // Arrange
        repository.WriteBuildFile("eng/tests.props", RunnerReference);
        File.CreateSymbolicLink(Path.Combine(repository.Root, TestsProps), Path.Combine("..", "eng", "tests.props"));
        repository.AddSdkProject(SharedTests);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests, SharedTests]);
    }

    [Fact]
    public async Task A_project_that_removes_the_shared_package_reference_is_no_test_project()
    {
        // Arrange
        const string support = "tests/Support/Support.csproj";
        repository.WriteBuildFile(TestsProps, RunnerReference);
        repository.AddSdkProject(support, """<ItemGroup><PackageReference Remove="xunit.v3.mtp-v2" /></ItemGroup>""");

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests]);
        plan.BuildProjects.ShouldContain(support);
    }

    [Theory]
    [InlineData("tests/Odd (a) 100% $x;y@z/Odd's Tests.csproj", "")]
    [InlineData("tests/Multi.Tests/Multi.Tests.csproj", "<PropertyGroup><TargetFramework /><TargetFrameworks>net10.0;net11.0</TargetFrameworks></PropertyGroup>")]
    public async Task A_project_with_a_special_path_or_several_target_frameworks_gets_an_answer(string project, string content)
    {
        // Arrange
        repository.WriteBuildFile(TestsProps, RunnerReference);
        repository.AddSdkProject(project, content);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldContain(project);
    }

    [Theory]
    [InlineData("net10.0")]
    [InlineData("net11.0")]
    public async Task A_shared_reference_for_one_of_several_target_frameworks_makes_a_test_project(string framework)
    {
        // Arrange
        repository.WriteBuildFile("tests/Directory.Build.targets", $"""
            <ItemGroup Condition="'$(TargetFramework)' == '{framework}'"><PackageReference Include="xunit.v3.mtp-v2" /></ItemGroup>
            """);
        repository.AddSdkProject(SharedTests, "<PropertyGroup><TargetFramework /><TargetFrameworks>net10.0;net11.0</TargetFrameworks></PropertyGroup>");

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests, SharedTests]);
    }

    [Theory]
    [InlineData("$(SolutionDir)eng/tests.props", "'$(SolutionName)' == 'SharedKernel'")]
    [InlineData("$(SolutionDir)eng/tests.props", "Exists('$(SolutionPath)')")]
    [InlineData("$(SolutionDir)eng/tests.props", "'$(SolutionFileName)' == 'SharedKernel$(SolutionExt)'")]
    public async Task A_project_sees_the_properties_of_the_solution(string import, string condition)
    {
        // Arrange
        repository.WriteBuildFile("eng/tests.props", RunnerReference);
        repository.WriteBuildFile(TestsProps, $"""<Import Project="{import}" Condition="{condition}" />""");
        repository.AddSdkProject(SharedTests);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests, SharedTests]);
    }

    [Fact]
    public async Task What_a_restore_generated_does_not_change_the_answer()
    {
        // Arrange
        // WHY: NuGet puts this condition on the package imports that it generates; its own restore evaluates without them too.
        repository.WriteBuildFile("src/Library/obj/Library.csproj.nuget.g.props", """
            <ImportGroup Condition="'$(ExcludeRestorePackageImports)' != 'true'"><Import Project="$(MSBuildThisFileDirectory)package.props" /></ImportGroup>
            """);
        repository.WriteBuildFile("src/Library/obj/package.props", TestProperty);

        // Act
        var plan = await repository.SelectEverything();

        // Assert
        SliceTests.Of(plan, "library").ShouldBe([OwnTests], "A fresh checkout has no such file, and both must select the same tests.");
    }

    [Fact]
    public async Task Selection_fails_when_a_project_cannot_be_evaluated()
    {
        // Arrange
        repository.WriteFile(TestsProps, "<Project>");
        repository.AddSdkProject(SharedTests);
        Func<Task> select = repository.SelectEverything;

        // Act
        var exception = await select.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("MSBuild could not evaluate which projects are test projects.", StringComparison.Ordinal);
        exception.Message.ShouldContain("Directory.Build.props", StringComparison.Ordinal);
        repository.PlanDirectory.ShouldNotExistAsDirectory("A failed selection leaves no plan.");
    }

    [Fact]
    public async Task Selection_fails_and_names_a_project_that_does_not_answer()
    {
        // Arrange
        repository.AddProject(SharedTests, "<Project />");
        Func<Task> select = repository.SelectEverything;

        // Act
        var exception = await select.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(SharedTests, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(Library, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{ "TargetResults": { "AskWhichAreTestProjects": { "Items": [{ "Identity": 1 }] } } }""")]
    public async Task An_answer_that_cannot_be_read_is_a_failure(string answer)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> read = async () => await TestProjectQuery.Read(repository.Root, Solution, [Library], (_, _, _, _) => Task.FromResult(answer), ct);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("MSBuild gave no readable answer to which projects are test projects.");
    }

    [Fact]
    public async Task MSBuild_runs_in_the_root_with_the_token_and_without_worker_nodes()
    {
        // Arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var calls = new List<ProcessCall>();
        var answer = TestProjectAnswers.Answer((Path.Combine(repository.Root, "src", "Library", "Library.csproj"), "true"));

        // Act
        var tests = await TestProjectQuery.Read(repository.Root, Solution, [Library], (fileName, arguments, directory, token) =>
        {
            calls.Add(new ProcessCall(fileName, arguments, directory, token));
            return Task.FromResult(answer);
        }, cancellation.Token);

        // Assert
        tests.ShouldBe([Library]);
        var call = calls.ShouldHaveSingleItem();
        call.FileName.ShouldBe("dotnet");
        call.WorkingDirectory.ShouldBe(repository.Root, "The global.json of the repository selects the SDK.");
        call.Token.ShouldBe(cancellation.Token);
        call.Arguments.ShouldContain("-maxCpuCount:1", "A worker node needs a socket, which a sandbox can refuse.");
        File.Exists(call.Arguments[1]).ShouldBeFalse("The question is a temporary file.");
    }

    [Fact]
    public async Task MSBuild_does_not_run_when_there_is_no_project_to_ask_about()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var processes = new List<string>();

        // Act
        var tests = await TestProjectQuery.Read(repository.Root, Solution, [], (fileName, _, _, _) => { processes.Add(fileName); return Task.FromResult(string.Empty); }, ct);

        // Assert
        tests.ShouldBeEmpty();
        processes.ShouldBeEmpty();
    }

    /// <summary>Deletes the repository.</summary>
    public void Dispose() => repository.Dispose();
}
