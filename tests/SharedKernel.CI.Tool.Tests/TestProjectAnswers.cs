using System.Text.Json;
using System.Xml.Linq;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Answers the question to MSBuild which projects are test projects, for repositories whose project files MSBuild cannot evaluate.</summary>
internal static class TestProjectAnswers
{
    /// <summary>
    /// Returns the answer that no project of the question is a test project, or <see langword="null"/> when the request is
    /// another one. Selection asks only about projects whose own file does not say that they are test projects.
    /// </summary>
    public static string? Find(string fileName, string[] arguments) =>
        fileName == "dotnet" && arguments is ["msbuild", var question, "-getTargetResult:AskWhichAreTestProjects", ..]
            ? Answer([.. XDocument.Load(question).Descendants("Candidate").Select(static candidate => (candidate.Attribute("Include")!.Value, "false"))])
            : null;

    /// <summary>Returns what MSBuild prints for a project path and its <c>IsTest</c> value each.</summary>
    public static string Answer(params (string Path, string IsTest)[] answers) => JsonSerializer.Serialize(new
    {
        TargetResults = new
        {
            AskWhichAreTestProjects = new
            {
                Result = "Success",
                Items = answers.Select(static answer => new { Identity = answer.Path, answer.IsTest }),
            },
        },
    });
}
