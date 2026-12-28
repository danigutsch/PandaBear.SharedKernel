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
        if (skills is null)
        {
            return null;
        }

        var source = new OrderedSkillSource(skills.Sources, place => async (_, script, arguments, _, ct) => await Run(skills, place.Directory, script.FullPath, arguments, ct).ConfigureAwait(false));
        if (!source.HasPlaces)
        {
            source.Dispose();
            return null;
        }

        var builder = new AgentSkillsProviderBuilder()
            .UseSource(source)

            // WHY: Nobody is there to approve a call. Skills come from a trusted copy, and their scripts run in the sandbox.
            .UseOptions(static options =>
            {
                options.DisableLoadSkillApproval = true;
                options.DisableReadSkillResourceApproval = true;
                options.DisableRunSkillScriptApproval = true;
            });
        if (skills.Filter is { } filter)
        {
            builder.UseFilter((skill, _) => filter(source.InfoOf(skill)));
        }

        return builder.Build();
    }

    private static async Task<string> Run(AgentSkills skills, string directory, string script, JsonElement? arguments, CancellationToken ct)
    {
        IEnumerable<string> list = arguments switch
        {
            null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => [],
            { ValueKind: JsonValueKind.Array } items => items.EnumerateArray().Select(static item => item.ValueKind is JsonValueKind.String ? item.GetString()! : item.GetRawText()),
            _ => throw new AgentToolException("The arguments must be a list of texts."),
        };
        var path = Path.GetRelativePath(directory, script).Replace('\\', '/');
        return await CommandRunner.Run(skills.Sandbox, skills.Command with { Arguments = [.. ScriptProgram.Find(script), $"{SandboxCommand.AssetsPath}/{path}", .. list], Assets = directory }, ct).ConfigureAwait(false);
    }
}
