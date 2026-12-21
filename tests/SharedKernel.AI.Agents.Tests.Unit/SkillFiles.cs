using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A directory with one skill.</summary>
internal static class SkillFiles
{
    /// <summary>Creates the directory.</summary>
    internal static TestFiles Create() => new TestFiles()
        .Add("release-notes/SKILL.md", "---\nname: release-notes\ndescription: Writes release notes.\n---\nList the changes. Read style.md and run scripts/list.sh.\n")
        .Add("release-notes/style.md", "Short sentences.")
        .Add("release-notes/scripts/list.sh", "#!/bin/sh\necho done");

    /// <summary>Creates a call that runs its script.</summary>
    internal static FunctionCallContent Call(params string[] arguments) =>
        ScriptedModel.Call("1", "run_skill_script", new() { ["skillName"] = "release-notes", ["scriptName"] = "scripts/list.sh", ["arguments"] = JsonSerializer.SerializeToElement(arguments) });
}
