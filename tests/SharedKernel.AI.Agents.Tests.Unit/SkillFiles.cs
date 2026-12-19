using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A directory with one skill.</summary>
internal static class SkillFiles
{
    /// <summary>Creates the directory.</summary>
    internal static TestFiles Create(string script = "list.sh", string text = "#!/bin/sh\necho done") => new TestFiles()
        .Add("release-notes/SKILL.md", "---\nname: release-notes\ndescription: Writes release notes.\n---\nList the changes. Read style.md and run scripts/list.sh.\n")
        .Add("release-notes/style.md", "Short sentences.")
        .Add($"release-notes/scripts/{script}", text);

    /// <summary>Creates a call that runs its script.</summary>
    internal static FunctionCallContent Call(params string[] arguments) => CallOf("list.sh", arguments);

    /// <summary>Creates a call that runs the script with a name.</summary>
    internal static FunctionCallContent CallOf(string script, params string[] arguments) =>
        ScriptedModel.Call("1", "run_skill_script", new() { ["skillName"] = "release-notes", ["scriptName"] = $"scripts/{script}", ["arguments"] = JsonSerializer.SerializeToElement(arguments) });
}
