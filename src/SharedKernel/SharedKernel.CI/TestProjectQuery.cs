using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace SharedKernel.CI;

/// <summary>
/// Asks MSBuild which projects are test projects, so that shared build files, imports and conditions count as they do in a
/// build. One <c>dotnet msbuild</c> process evaluates the projects and runs their initial targets. It compiles and restores
/// nothing, and it starts no worker node, which would need a socket.
/// </summary>
internal static class TestProjectQuery
{
    /// <summary>The package whose reference makes a project a test project.</summary>
    public const string RunnerPackage = "xunit.v3.mtp-v2";

    /// <summary>The property that makes a project a test project.</summary>
    public const string TestProjectProperty = "IsTestProject";

    /// <summary>The item type of the evaluated projects in the question.</summary>
    public const string CandidateItem = "Candidate";

    /// <summary>The metadata of an answer that is <c>true</c> for a test project.</summary>
    public const string IsTestMetadata = "IsTest";

    /// <summary>The target of the question, whose result is one item for each project that answered.</summary>
    public const string QuestionTarget = "AskWhichAreTestProjects";

    private const string AnswerTargetsName = "answer.targets";
    private const string QuestionName = "question.proj";

    // Characters that MSBuild reads as syntax in an item include.
    private static readonly SearchValues<char> Special = SearchValues.Create("%$@'();?*");

    // WHY: The imports that a restore generates are left out, so a fresh checkout and a restored one give the same answer.
    private const string Question = $"""
        <Project>
          <Target Name="{QuestionTarget}" Returns="@(Answer)">
            <MSBuild Projects="@({CandidateItem})" Targets="AnswerIsTestProject" SkipNonexistentTargets="true" Properties="CustomAfterMicrosoftCommonTargets=$(MSBuildThisFileDirectory){AnswerTargetsName};CustomAfterMicrosoftCommonCrossTargetingTargets=$(MSBuildThisFileDirectory){AnswerTargetsName};ExcludeRestorePackageImports=true;SolutionDir=$(SolutionDir);SolutionExt=$(SolutionExt);SolutionFileName=$(SolutionFileName);SolutionName=$(SolutionName);SolutionPath=$(SolutionPath)">
              <Output TaskParameter="TargetOutputs" ItemName="Answer" />
            </MSBuild>
          </Target>
        </Project>
        """;

    // WHY: A project with several target frameworks is evaluated once without one, where a condition on the framework does not
    // hold, so it asks itself again for each framework.
    private const string AnswerTargets = $"""
        <Project>
          <Target Name="AnswerIsTestProject" Returns="@(TestProjectAnswer)">
            <ItemGroup>
              <TestProjectRunner Include="@(PackageReference)" Condition="'%(Identity)' == '{RunnerPackage}'" />
              <TestProjectFramework Include="$(TargetFrameworks)" Condition="'$(IsCrossTargetingBuild)' == 'true'" />
            </ItemGroup>
            <MSBuild Projects="$([MSBuild]::Escape('$(MSBuildProjectFullPath)'))" Targets="AnswerIsTestProject" Properties="TargetFramework=%(TestProjectFramework.Identity)" Condition="'@(TestProjectFramework)' != ''">
              <Output TaskParameter="TargetOutputs" ItemName="TestProjectFrameworkAnswer" />
            </MSBuild>
            <ItemGroup>
              <TestProjectRunner Include="@(TestProjectFrameworkAnswer)" Condition="'%(TestProjectFrameworkAnswer.{IsTestMetadata})' == 'true'" />
            </ItemGroup>
            <PropertyGroup>
              <TestProjectAnswerValue>false</TestProjectAnswerValue>
              <TestProjectAnswerValue Condition="'@(TestProjectRunner)' != '' or '$({TestProjectProperty})' == 'true'">true</TestProjectAnswerValue>
            </PropertyGroup>
            <ItemGroup>
              <TestProjectAnswer Include="$([MSBuild]::Escape('$(MSBuildProjectFullPath)'))" {IsTestMetadata}="$(TestProjectAnswerValue)" />
            </ItemGroup>
          </Target>
        </Project>
        """;

    /// <summary>Returns the test projects among <paramref name="projects"/>.</summary>
    /// <param name="root">The repository root, where MSBuild runs.</param>
    /// <param name="solution">The repository-relative solution path, whose properties the projects see as in a build of the solution.</param>
    /// <param name="projects">The repository-relative project paths.</param>
    /// <param name="run">Runs a child process and returns its standard output.</param>
    /// <param name="ct">Cancels MSBuild.</param>
    /// <exception cref="InvalidOperationException">MSBuild failed or did not answer for a project.</exception>
    public static async Task<IReadOnlyList<string>> Read(
        string root, string solution, IReadOnlyCollection<string> projects, Func<string, string[], string, CancellationToken, Task<string>> run, CancellationToken ct)
    {
        if (projects.Count == 0)
        {
            return [];
        }

        var candidates = projects.ToDictionary(project => Path.GetFullPath(project, root), static project => project, StringComparer.Ordinal);
        var directory = Directory.CreateTempSubdirectory("ci-test-projects-");
        try
        {
            var question = XElement.Parse(Question);
            var solutionPath = Path.GetFullPath(solution, root);
            question.AddFirst(new XElement(
                "PropertyGroup",
                new XElement("SolutionDir", Escape(Path.GetDirectoryName(solutionPath) + Path.DirectorySeparatorChar)),
                new XElement("SolutionExt", Escape(Path.GetExtension(solutionPath))),
                new XElement("SolutionFileName", Escape(Path.GetFileName(solutionPath))),
                new XElement("SolutionName", Escape(Path.GetFileNameWithoutExtension(solutionPath))),
                new XElement("SolutionPath", Escape(solutionPath))));
            question.AddFirst(new XElement("ItemGroup", candidates.Keys.Select(static path => new XElement(CandidateItem, new XAttribute("Include", Escape(path))))));
            var questionPath = Path.Combine(directory.FullName, QuestionName);
            await File.WriteAllTextAsync(questionPath, question.ToString(), ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, AnswerTargetsName), AnswerTargets, ct).ConfigureAwait(false);

            // WHY: Response files beside or above the temporary directory are not the repository's, so none is read.
            string[] arguments = ["msbuild", questionPath, "-getTargetResult:" + QuestionTarget, "-maxCpuCount:1", "-nodeReuse:false", "-noAutoResponse", "-nologo"];
            string output;
            try
            {
                output = await run("dotnet", arguments, root, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException exception) when (!ct.IsCancellationRequested)
            {
                throw new InvalidOperationException("MSBuild could not evaluate which projects are test projects. " + exception.Message, exception);
            }

            return Parse(output, candidates);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static List<string> Parse(string output, Dictionary<string, string> candidates)
    {
        var tests = new List<string>();
        var unanswered = new HashSet<string>(candidates.Values, StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(output);
            foreach (var answer in document.RootElement.GetProperty("TargetResults").GetProperty(QuestionTarget).GetProperty("Items").EnumerateArray())
            {
                if (candidates.TryGetValue(answer.GetProperty("Identity").GetString()!, out var project)
                    && unanswered.Remove(project)
                    && answer.GetProperty(IsTestMetadata).GetString() == "true")
                {
                    tests.Add(project);
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException("MSBuild gave no readable answer to which projects are test projects.", exception);
        }

        // WHY: Selection would leave out such a project without a word if it is a test project.
        return unanswered.Count == 0
            ? tests
            : throw new InvalidOperationException(
                "MSBuild did not say whether these projects are test projects, because they do not import its common targets: "
                + string.Join(", ", unanswered.Order(StringComparer.Ordinal)) + ".");
    }

    private static string Escape(string path)
    {
        var escaped = new StringBuilder(path.Length);
        foreach (var character in path)
        {
            _ = Special.Contains(character)
                ? escaped.Append(CultureInfo.InvariantCulture, $"%{(int)character:X2}")
                : escaped.Append(character);
        }

        return escaped.ToString();
    }
}
