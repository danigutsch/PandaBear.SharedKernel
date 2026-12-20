using System.Text.Json;
using Microsoft.Extensions.AI;
using SharedKernel.Sandbox.Containers;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks that an agent can load skills, and that their scripts run only in the sandbox.</summary>
public sealed class AgentSkillsTests
{
    [Fact]
    public async Task The_agent_sees_the_names_of_skills_and_loads_one()
    {
        // Arrange
        using var files = SkillFiles.Create();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, new FakeSandbox(), FakeSandbox.Shell) };
        session.Model
            .Answers(ScriptedModel.Call("1", "load_skill", new() { ["skillName"] = "release-notes" }))
            .Answers(ScriptedModel.Call("2", "read_skill_resource", new() { ["skillName"] = "release-notes", ["resourceName"] = "style.md" }))
            .Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var instructions = session.Model.Options[0].ShouldNotBeNull().Instructions.ShouldNotBeNull();
        instructions.ShouldStartWith("Be careful.", StringComparison.Ordinal);
        instructions.ShouldContain("Writes release notes.", StringComparison.Ordinal);
        instructions.ShouldNotContain("List the changes.", StringComparison.Ordinal);
        var results = session.Log.Entries.Where(static entry => entry.Kind is AgentEventKind.ToolResult).ToArray();
        results[0].Text.ShouldContain("List the changes.", StringComparison.Ordinal);
        results[1].Text.ShouldContain("Short sentences.", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_script_runs_in_the_sandbox_from_the_trusted_copy()
    {
        // Arrange
        using var files = SkillFiles.Create();
        var sandbox = new FakeSandbox();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, sandbox, FakeSandbox.Shell) };
        session.Model.Answers(SkillFiles.Call("a b", "$(id)")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var command = sandbox.Commands.ShouldHaveSingleItem();
        command.Arguments.ShouldBe(["/bin/sh", "/assets/release-notes/scripts/list.sh", "a b", "$(id)"]);
        command.Assets.ShouldBe(files.Root);
        command.Access.ShouldBe(SandboxAccess.Isolated);
        command.Workspace.ShouldBe(FakeSandbox.Shell.Workspace);
        session.Model.LastResults.ShouldBe(["Exit code 0.\nOutput:\ndone"]);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("list.sh", "#!/bin/sh -e\necho hi\n", "/bin/sh", "-e")]
    [InlineData("list.sh", "#! /usr/bin/env bash\r\necho hi\r\n", "/usr/bin/env", "bash")]
    [InlineData("list.py", "#!/usr/bin/env -S uv run\nprint()\n", "/usr/bin/env", "-S uv run")]
    [InlineData("list.sh", "echo hi\n", "sh")]
    [InlineData("list.sh", "", "sh")]
    [InlineData("list.sh", "#!\necho hi\n", "sh")]
    [InlineData("list.py", "print()\n", "python3")]
    [InlineData("list.js", "console.log(1)\n", "node")]
    public async Task A_script_needs_no_permission_to_execute(string name, string text, params string[] program)
    {
        // Arrange
        using var files = SkillFiles.Create(name, text);
        var sandbox = new FakeSandbox();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, sandbox, FakeSandbox.Shell) };
        session.Model.Answers(SkillFiles.CallOf(name, "a b")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        sandbox.Commands.ShouldHaveSingleItem().Arguments.ShouldBe([.. program, $"/assets/release-notes/scripts/{name}", "a b"]);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_sandbox_that_breaks_under_a_script_ends_the_session()
    {
        // Arrange
        using var files = SkillFiles.Create();
        var session = new TestSession();
        var sandbox = new FakeSandbox(static _ => throw new InvalidOperationException("Podman is missing."));
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, sandbox, FakeSandbox.Shell) };
        session.Model.Answers(SkillFiles.Call()).Answers(new TextContent("Done."));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Podman is missing.");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Arguments_that_are_no_texts_reach_the_script_as_they_are()
    {
        // Arrange
        using var files = SkillFiles.Create();
        var sandbox = new FakeSandbox();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, sandbox, FakeSandbox.Shell) };
        var call = SkillFiles.Call();
        call.Arguments.ShouldNotBeNull()["arguments"] = JsonSerializer.SerializeToElement(new object[] { 12, "--all", true });
        session.Model.Answers(call).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        sandbox.Commands.ShouldHaveSingleItem().Arguments.TakeLast(3).ShouldBe(["12", "--all", "true"]);
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_script_can_run_without_arguments(bool isNull)
    {
        // Arrange
        using var files = SkillFiles.Create();
        var sandbox = new FakeSandbox();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.Root, sandbox, FakeSandbox.Shell) };
        var call = SkillFiles.Call();
        call.Arguments.ShouldNotBeNull()["arguments"] = isNull ? JsonSerializer.SerializeToElement<string?>(null) : null;
        session.Model.Answers(call).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        sandbox.Commands.ShouldHaveSingleItem().Arguments.ShouldBe(["/bin/sh", "/assets/release-notes/scripts/list.sh"]);
    }

    [Fact]
    public async Task A_repository_without_skills_adds_no_tools()
    {
        // Arrange
        using var files = new TestFiles();
        var session = new TestSession();
        session.Assignment = session.Assignment with { Skills = new AgentSkills(files.At("missing"), new FakeSandbox(), FakeSandbox.Shell) };
        session.Model.Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var options = session.Model.Options[0].ShouldNotBeNull();
        options.Instructions.ShouldBe("Be careful.");
        options.Tools.ShouldNotBeNull().ShouldHaveSingleItem();
    }
}
