using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Test helpers for the settings sync command.</summary>
internal static class GitHubSettingsSyncTestOperations
{
    /// <summary>Runs <c>github sync-settings</c> with the given repository configuration and handler, and returns its exit code, output, and error.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(string configuration, TestHttpMessageHandler handler, params string[] options)
    {
        using var workspace = GitHubLabelSyncTestOperations.CreateWorkspace(configuration);
        using var client = new HttpClient(handler, disposeHandler: false);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        List<string> arguments = ["github", "sync-settings", "--repository", "owner/repository", "--root", workspace.RootPath, .. options];
        var exitCode = await RepoConfigToolRunner.Run(arguments, output, error, Path.GetTempPath(), client, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Returns the parameters of the rule with the type.</summary>
    public static JsonElement Parameters(JsonDocument ruleset, string type) =>
        ruleset.RootElement.GetProperty("rules").EnumerateArray().Single(rule => rule.GetProperty("type").GetString() == type).GetProperty("parameters");
}
