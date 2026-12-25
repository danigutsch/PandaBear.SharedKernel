using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Writes Stryker mutation reports of <c>src/Dependent/A.cs</c> as a shard job uploads them.</summary>
internal static class MutationReportFile
{
    private const string Source = "class A\n{\n    bool F(int x) => x > 1;\n    string S = \"s\";\n}\n";

    /// <summary>Returns the JSON of one mutant of a report. An <c>Ignored</c> mutant is outside the run unless <paramref name="reason"/> says otherwise.</summary>
    public static string Mutant(int id, string status, string mutator, int line, int column, int endLine, int endColumn, string replacement, bool isStatic = false, string reason = "Removed by mutate filter") =>
        $$"""{ "id": "{{id}}", "mutatorName": "{{mutator}}", "replacement": {{JsonSerializer.Serialize(replacement)}}, "location": { "start": { "line": {{line}}, "column": {{column}} }, "end": { "line": {{endLine}}, "column": {{endColumn}} } }, "status": "{{status}}", "statusReason": "{{(status == "Ignored" ? reason : string.Empty)}}", "static": {{(isStatic ? "true" : "false")}} }""";

    /// <summary>Writes the report of <paramref name="job"/> for the config in <c>tests/Core.Tests</c> under <c>reports</c>.</summary>
    public static void Write(RepositoryTestScope scope, string job, params string[] mutants) =>
        scope.WriteFile(
            "reports/" + job + "/tests/Core.Tests/StrykerOutput/2026-01-01.00-00-00/reports/mutation-report.json",
            "{ \"files\": { \"/work/src/Dependent/A.cs\": { \"source\": " + JsonSerializer.Serialize(Source) + ", \"mutants\": [" + string.Join(", ", mutants) + "] } } }");
}
