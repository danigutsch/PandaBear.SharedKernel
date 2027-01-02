using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Adds the pin of a second upstream repository, and its package in the feed, to a consumer.</summary>
internal static class SeveralUpstreamsScenario
{
    /// <summary>The repository of the second upstream.</summary>
    public const string Repository = "danigutsch/PandaBear.SharedKernel.AI";

    /// <summary>The ID of the package that the second upstream provides.</summary>
    public const string Package = "PandaBear.SharedKernel.AI.Tool";

    /// <summary>The name of the pin of the second upstream.</summary>
    public const string PinName = "ai-candidate.json";

    /// <summary>Writes the package <paramref name="packageId"/> at <paramref name="version"/> and a pin that names it; returns the path of the pin.</summary>
    public static string AddSecondUpstream(this CandidateStagingScope scope, string version, string packageId = Package, bool wrongHash = false)
    {
        var name = packageId + "." + version + ".nupkg";
        var content = Encoding.UTF8.GetBytes("second upstream");
        File.WriteAllBytes(Path.Combine(scope.Feed, name), content);
        var pin = new JsonObject
        {
            ["libraryRepository"] = Repository,
            ["libraryRevision"] = new string('b', 40),
            ["libraryDirty"] = false,
            ["packageVersion"] = version,
            ["packageSha256"] = new JsonObject { [name] = wrongHash ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(content)) },
        };
        var path = Path.Combine(Path.GetDirectoryName(scope.PinPath)!, PinName);
        File.WriteAllText(path, pin.ToJsonString());
        return path;
    }

    /// <summary>Runs <c>stage-candidate</c> for both pins from the feed, with <paramref name="extra"/> arguments.</summary>
    public static async Task<CommandRun> StageBoth(this CandidateStagingScope scope, string secondPin, CancellationToken ct, params string[] extra)
    {
        using var server = FakeReleaseServer.For(scope);
        return await RepositoryToolInvocation.Run(
            scope.Base,
            ["stage-candidate", "--pin", scope.PinPath, "--pin", secondPin, "--output", scope.Output, "--root", scope.Root, .. extra],
            new ProcessLog().Run,
            CandidateStagingTestServices.Create(new CandidateGit(), server),
            ct);
    }

    /// <summary>Returns a tool manifest with the tool of the second upstream at the previous version and the CI tool at <paramref name="version"/>.</summary>
    public static string ToolManifest(string version) =>
        """{"tools":{"pandabear.sharedkernel.ai.tool":{"version":"<old>"},"PandaBear.SharedKernel.CI.Tool":{"version":"<moved>"}}}"""
            .Replace("<old>", CandidateAdoptionScenario.PreviousVersion, StringComparison.Ordinal)
            .Replace("<moved>", version, StringComparison.Ordinal);
}
