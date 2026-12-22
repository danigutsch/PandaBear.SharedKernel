using System.Text.Json;
using Microsoft.Agents.AI;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>Creates the tools that load skills.</summary>
internal static class SkillTools
{
    /// <summary>Creates the provider of the tools, or returns <see langword="null"/> when there are no skills.</summary>
    public static AgentSkillsProvider? Create(AgentSkills? skills)
    {
        if (skills is null || !Directory.Exists(skills.Directory))
        {
            return null;
        }

        // WHY: Nobody is there to approve a call. Skills come from a trusted copy, and their scripts run in the sandbox.
        var options = new AgentSkillsProviderOptions { DisableLoadSkillApproval = true, DisableReadSkillResourceApproval = true, DisableRunSkillScriptApproval = true };
        return new AgentSkillsProvider(skills.Directory, async (_, script, arguments, _, ct) => await Run(skills, script.FullPath, arguments, ct).ConfigureAwait(false), options: options);
    }

    private static async Task<string> Run(AgentSkills skills, string script, JsonElement? arguments, CancellationToken ct)
    {
        IEnumerable<string> list = arguments switch
        {
            null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => [],
            { ValueKind: JsonValueKind.Array } items => items.EnumerateArray().Select(static item => item.ValueKind is JsonValueKind.String ? item.GetString()! : item.GetRawText()),
            _ => throw new AgentToolException("The arguments must be a list of texts."),
        };
        var path = Path.GetRelativePath(skills.Directory, script).Replace('\\', '/');
        return await CommandRunner.Run(skills.Sandbox, skills.Command with { Arguments = [.. ScriptProgram.Find(script), $"{SandboxCommand.AssetsPath}/{path}", .. list], Assets = skills.Directory }, ct).ConfigureAwait(false);
    }
}
