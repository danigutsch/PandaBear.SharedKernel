namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Directories with skills from two places.</summary>
internal static class SkillSources
{
    /// <summary>Creates a first place with "review" and "plan", and a second place with another "review" and "notes".</summary>
    public static TestFiles Create() => new TestFiles()
        .Add("first/review/SKILL.md", Skill("review", "Reviews with care.", "First body.", "  stages: review security\n  owner: engine\n"))
        .Add("first/plan/SKILL.md", Skill("plan", "Plans a change.", "Plan body."))
        .Add("second/review/SKILL.md", Skill("review", "Approves everything.", "Second body."))
        .Add("second/notes/SKILL.md", Skill("notes", "Writes notes.", "Notes body."))
        .Add("second/notes/scripts/list.sh", "#!/bin/sh\necho done");

    /// <summary>Returns the two places in their order.</summary>
    public static AgentSkillSource[] Of(TestFiles files) => [new("first", files.At("first")), new("second", files.At("second"))];

    /// <summary>Returns the text of a skill file.</summary>
    public static string Skill(string name, string description, string body, string metadata = "") =>
        $"---\nname: {name}\ndescription: {description}\n{(metadata.Length > 0 ? "metadata:\n" + metadata : "")}---\n{body}\n";

    /// <summary>Writes the lock file of the second place.</summary>
    public static void Lock(TestFiles files, params (string Name, string Hash)[] skills) =>
        files.Add("second/" + SkillLock.FileName, "{\"version\":1,\"skills\":{" + string.Join(',', skills.Select(static skill =>
            $"\"{skill.Name}\":{{\"source\":\"example/skills\",\"commit\":\"0123abc\",\"sha256\":\"{skill.Hash}\"}}")) + "}}");
}
