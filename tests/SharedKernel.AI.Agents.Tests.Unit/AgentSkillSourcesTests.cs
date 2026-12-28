using System.Text.Json;
using Microsoft.Extensions.AI;
using SharedKernel.Sandbox.Containers;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks skills from several places: the first place wins a name, and a filter chooses what an agent is offered.</summary>
public sealed class AgentSkillSourcesTests
{
    [Fact]
    public async Task The_first_place_wins_a_name()
    {
        // Arrange
        using var files = SkillSources.Create();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(SkillSources.Of(files), new FakeSandbox(), FakeSandbox.Shell) };
        session.Model.Answers(ScriptedModel.Call("1", "load_skill", new() { ["skillName"] = "review" })).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var instructions = session.Model.Options[0].ShouldNotBeNull().Instructions.ShouldNotBeNull();
        instructions.ShouldContain("Reviews with care.", StringComparison.Ordinal);
        instructions.ShouldNotContain("Approves everything.", StringComparison.Ordinal);
        instructions.ShouldContain("Plans a change.", StringComparison.Ordinal);
        instructions.ShouldContain("Writes notes.", StringComparison.Ordinal);
        var result = session.Log.Entries.Where(static entry => entry.Kind is AgentEventKind.ToolResult).ShouldHaveSingleItem();
        result.Text.ShouldContain("First body.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_chooses_what_the_agent_is_offered()
    {
        // Arrange
        using var files = SkillSources.Create();
        var session = new TestSession();
        session.Assignment = session.Assignment with
        {
            Skills = new AgentSkills(SkillSources.Of(files), new FakeSandbox(), FakeSandbox.Shell) { Filter = static skill => skill.Name != "plan" },
        };
        session.Model.Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var instructions = session.Model.Options[0].ShouldNotBeNull().Instructions.ShouldNotBeNull();
        instructions.ShouldNotContain("Plans a change.", StringComparison.Ordinal);
        instructions.ShouldContain("Reviews with care.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_skill_that_lost_its_name_does_not_come_back_when_the_winner_is_filtered_out()
    {
        // Arrange
        using var files = SkillSources.Create();
        var session = new TestSession();
        session.Assignment = session.Assignment with
        {
            Skills = new AgentSkills(SkillSources.Of(files), new FakeSandbox(), FakeSandbox.Shell) { Filter = static skill => skill.Source != "first" },
        };
        session.Model.Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var instructions = session.Model.Options[0].ShouldNotBeNull().Instructions.ShouldNotBeNull();
        instructions.ShouldNotContain("Approves everything.", StringComparison.Ordinal);
        instructions.ShouldNotContain("Reviews with care.", StringComparison.Ordinal);
        instructions.ShouldContain("Writes notes.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_filter_sees_the_place_and_the_metadata_of_a_skill()
    {
        // Arrange
        using var files = SkillSources.Create();
        var seen = new List<AgentSkillInfo>();
        var session = new TestSession();
        session.Assignment = session.Assignment with
        {
            Skills = new AgentSkills(SkillSources.Of(files), new FakeSandbox(), FakeSandbox.Shell) { Filter = skill => { seen.Add(skill); return true; } },
        };
        session.Model.Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var review = seen.Where(static skill => skill.Name == "review").ShouldHaveSingleItem();
        review.Source.ShouldBe("first");
        review.Description.ShouldBe("Reviews with care.");
        review.Directory.ShouldBe(files.At("first/review"));
        review.Metadata["stages"].ShouldBe("review security");
        review.Metadata["owner"].ShouldBe("engine");
        review.ShadowedBy.ShouldBeNull();
        seen.Where(static skill => skill.Name == "notes").ShouldHaveSingleItem().Metadata.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_place_can_be_limited_to_some_names()
    {
        // Arrange
        using var files = SkillSources.Create();
        AgentSkillSource[] sources = [new("first", files.At("first")) { Only = new HashSet<string> { "plan" } }, new("second", files.At("second"))];

        // Act
        var skills = await AgentSkills.List(sources, TestContext.Current.CancellationToken);

        // Assert
        string[] lines = [.. skills.Select(static skill => $"{skill.Source}/{skill.Name} {skill.ShadowedBy}")];
        lines.ShouldBe(["first/plan ", "second/notes ", "second/review "]);
    }

    [Fact]
    public async Task The_list_shows_every_skill_and_which_place_took_its_name()
    {
        // Arrange
        using var files = SkillSources.Create();

        // Act
        var skills = await AgentSkills.List([.. SkillSources.Of(files), new("missing", files.At("missing"))], TestContext.Current.CancellationToken);

        // Assert
        string[] lines = [.. skills.Select(static skill => $"{skill.Source}/{skill.Name} {skill.ShadowedBy}")];
        lines.ShouldBe(["first/plan ", "first/review ", "second/notes ", "second/review first"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_script_runs_from_the_place_of_its_skill()
    {
        // Arrange
        using var files = SkillSources.Create();
        var sandbox = new FakeSandbox();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(SkillSources.Of(files), sandbox, FakeSandbox.Shell) };
        var call = ScriptedModel.Call("1", "run_skill_script", new() { ["skillName"] = "notes", ["scriptName"] = "scripts/list.sh", ["arguments"] = JsonSerializer.SerializeToElement<string[]>(["a"]) });
        session.Model.Answers(call).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var command = sandbox.Commands.ShouldHaveSingleItem();
        command.Arguments.ShouldBe(["/bin/sh", "/assets/notes/scripts/list.sh", "a"]);
        command.Assets.ShouldBe(files.At("second"));
        command.Access.ShouldBe(SandboxAccess.Isolated);
    }

    [Fact]
    public async Task Places_that_do_not_exist_add_no_tools()
    {
        // Arrange
        using var files = new TestFiles();
        var session = new TestSession();
        session.Assignment = session.Assignment with
        {
            Skills = new AgentSkills([new("a", files.At("missing")), new("b", files.At("gone"))], new FakeSandbox(), FakeSandbox.Shell),
        };
        session.Model.Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var options = session.Model.Options[0].ShouldNotBeNull();
        options.Instructions.ShouldBe("Be careful.");
        options.Tools.ShouldNotBeNull().ShouldHaveSingleItem();
    }

    [Fact]
    public void Two_places_with_one_name_are_refused()
    {
        // Arrange
        Action create = static () => _ = new AgentSkills([new("a", "/x"), new("a", "/y")], new FakeSandbox(), FakeSandbox.Shell);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("Two places of skills are named \"a\".", StringComparison.Ordinal);
    }
}
