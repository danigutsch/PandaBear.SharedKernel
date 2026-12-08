using System.Text.Json;

namespace SharedKernel.Repository.Tests;

/// <summary>Builds the repositories, per-module reports, and evidence reads of the coverage ownership gate tests.</summary>
internal static class CoverageOwnershipScenarios
{
    private const string Report = "coverage.cobertura.xml";

    /// <summary>
    /// Returns a scope whose policy has the given <c>ownership</c> JSON, or no <c>ownership</c> property when it is
    /// <see langword="null"/>, project <c>src/Core.csproj</c>, and no reports.
    /// </summary>
    public static CoverageTestScope Scope(string? ownership = "{}")
    {
        var scope = new CoverageTestScope(0);
        File.Delete(Path.Combine(scope.Root, "coverage.xml"));
        scope.WriteFile("src/Core.csproj", "<Project />");
        if (ownership is null)
        {
            return scope;
        }

        scope.WriteFile(
            ".config/sharedkernel-ci.json",
            CoverageTestScope.Configuration(80).Replace("\"symbolDirectories\": [\"src\"]", "\"symbolDirectories\": [\"src\"], \"ownership\": " + ownership, StringComparison.Ordinal));
        return scope;
    }

    /// <summary>Writes the per-module report of <paramref name="testProject"/> in which only the lines of <paramref name="hit"/> of <c>src/Core.cs</c> are covered.</summary>
    public static void Write(CoverageTestScope scope, string testProject, int[] hit) =>
        scope.WriteFile(
            "results/" + testProject + "/net10.0_linux-x64/" + Report,
            CoverageTestScope.Report("src/Core.cs", Enumerable.Range(1, 5).Select(number => (number, hit.Contains(number), (string?)null))));

    /// <summary>Returns the names of the properties of the gate evidence, in order.</summary>
    public static string[] EvidenceProperties(CoverageTestScope scope)
    {
        using var gate = JsonDocument.Parse(scope.ReadFile("TestResults/coverage-gate.json"));
        return [.. gate.RootElement.EnumerateObject().Select(static property => property.Name)];
    }

    /// <summary>Returns <c>path:line,line</c> for each file under <c>incidentalOnly</c> in the gate evidence.</summary>
    public static string[] Incidental(CoverageTestScope scope)
    {
        using var gate = JsonDocument.Parse(scope.ReadFile("TestResults/coverage-gate.json"));
        return [.. gate.RootElement.GetProperty("incidentalOnly").EnumerateArray().Select(static file =>
            file.GetProperty("path").GetString() + ":" + string.Join(',', file.GetProperty("lines").EnumerateArray().Select(static line => line.GetInt32())))];
    }
}
