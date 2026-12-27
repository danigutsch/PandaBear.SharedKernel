using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using static SharedKernel.Workstation.Tests.Unit.AgentSettingsScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what the kind <c>json-settings</c> sets, adds, and keeps.</summary>
[Trait(TestTraitNames.CapabilityName, "AgentSettings")]
public sealed class JsonSettingsKindTests
{
    private const string Kind = "json-settings";

    private const string Domains = """{"set":{"domains":["public.example.test",{"$host":".config/example/agent-host"}]}}""";

    [Fact]
    public async Task Declared_members_are_set_at_any_depth_and_every_other_member_stays()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent
            .Declaring("""{"set":{"sandbox":{"enabled":true,"network":{"allowAllUnixSockets":false},"excludedCommands":[]}}}""")
            .WithInstalled("""{"model":"mine","sandbox":{"excludedCommands":["example"],"network":{"allowAllUnixSockets":true,"port":1}}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        var expected = JsonNode.Parse("""{"model":"mine","sandbox":{"enabled":true,"excludedCommands":[],"network":{"allowAllUnixSockets":false,"port":1}}}""");
        JsonNode.DeepEquals(settings, expected).ShouldBeTrue(settings.ToJsonString());
    }

    [Fact]
    public async Task Declared_entries_are_added_once_behind_those_of_the_user()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent
            .Declaring("""{"add":{"filesystem":{"allowWrite":["~/{{repositories}}","~/manual"],"deniedDomains":[]}}}""")
            .WithInstalled("""{"filesystem":{"allowWrite":["~/manual"]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["filesystem"]!["allowWrite"]).ShouldBe(["~/manual", "~/repos"]);
        Texts(settings["filesystem"]!["deniedDomains"]).ShouldBeEmpty();
    }

    [Fact]
    public async Task Settings_that_are_right_keep_their_bytes()
    {
        // Arrange
        const string original = """{ "b": [ 1, 2 ],   "a": {"x": true} }""";
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":{"x":true}},"add":{"b":[2]}}""").WithInstalled(original);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe(original);
    }

    [Fact]
    public async Task A_plan_changes_nothing_and_an_apply_needs_no_second_one()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":1}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());
        var isUntouched = !File.Exists(agent.Home.PathOf(Target));
        _ = await agent.Apply();

        // Assert
        observation.Descriptions().ShouldBe([$"create {Target}"]);
        isUntouched.ShouldBeTrue();
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_settings_are_for_the_owner_only()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":1}}""");
        agent.Home.WithInstalled(Target, """{"a":1}""", HomeFileModes.OwnerOnly | UnixFileMode.GroupRead);

        // Act
        _ = await agent.Apply();

        // Assert
        agent.Home.ModeOf(Target).ShouldBe(HomeFileModes.OwnerOnly);
    }

    [SymbolicLinkFact]
    public async Task Repositories_up_to_the_depth_give_their_entries()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        var first = agent.Repository("repos/first");
        var nested = agent.Repository("repos/group/nested");
        _ = agent.Repository("repos/group/deep/hidden-by-depth");
        _ = agent.Repository("repos/.hidden");
        agent.Home.WithInstalled("repos/worktree/.git", "gitdir: /elsewhere");
        Directory.CreateSymbolicLink(agent.Home.PathOf("repos/link"), first);
        agent.Declaring("""{"add":{"denyWrite":[{"$repositories":{"below":"{{repositories}}","depth":2,"entries":[".git/hooks",".git/config"]}}]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["denyWrite"]).ShouldBe(
        [
            Path.Join(first, ".git", "hooks"), Path.Join(first, ".git", "config"),
            Path.Join(nested, ".git", "hooks"), Path.Join(nested, ".git", "config"),
        ]);
    }

    [Fact]
    public async Task Entries_that_must_exist_are_left_out_when_they_are_missing()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        var repository = agent.Repository("repos/first");
        agent.Declaring(
            """{"set":{"deny":[{"$existing":"{{home}}/repos"},{"$existing":"{{home}}/missing"},{"$repositories":{"below":"repos","entries":[".git/config",".git/missing"],"existing":true}}]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["deny"]).ShouldBe([agent.Home.PathOf("repos"), Path.Join(repository, ".git", "config")]);
    }

    [Fact]
    public async Task A_directory_of_repositories_that_is_missing_gives_nothing()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"deny":[{"$repositories":{"below":"missing"}}]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["deny"]).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("forge.example.test")]
    [InlineData("Forge.Example.Test\n")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_private_file_adds_its_host(string content)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost(content);

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["domains"]).ShouldBe(["public.example.test", "forge.example.test"]);
    }

    [UnixTheory]
    [InlineData(null)]
    [InlineData("")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_that_was_withdrawn_is_removed(string? content)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithInstalled("""{"domains":["public.example.test","forge.example.test"]}""");
        if (content is not null)
        {
            agent.WithHost(content);
        }

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["domains"]).ShouldBe(["public.example.test"]);
    }

    [UnixTheory]
    [InlineData("*.example.test")]
    [InlineData("example")]
    [InlineData("192.0.2.1")]
    [InlineData("a.example.test\nb.example.test")]
    [InlineData("https://forge.example.test")]
    [InlineData("-a.example.test")]
    [InlineData("a_b.example.test")]
    [InlineData("a..example.test")]
    [UnsupportedOSPlatform("windows")]
    public async Task Anything_but_one_exact_host_is_refused_without_a_quote(string content)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost(content);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe($"{Target}: {HostFile} must hold one exact DNS name with a dot, and nothing else.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_file_that_others_can_read_is_refused()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost("forge.example.test", HomeFileModes.OwnerOnly | UnixFileMode.OtherRead);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe($"{Target}: {HostFile} must have the permissions 0600.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_file_that_is_a_link_is_refused()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost("forge.example.test");
        File.Move(agent.Home.PathOf(HostFile), agent.Home.PathOf("elsewhere"));
        File.CreateSymbolicLink(agent.Home.PathOf(HostFile), agent.Home.PathOf("elsewhere"));

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("a symbolic link is not followed", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"other":{}}""")]
    [InlineData("""{"set":[]}""")]
    [InlineData("""{"set":{"a":[{"$other":"x"}]}}""")]
    [InlineData("""{"set":{"a":[{"$existing":1}]}}""")]
    [InlineData("""{"set":{"a":[{"$host":"../outside"}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"../outside"}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","entries":["../../outside"]}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","depth":0}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","depth":9}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"other":"repos"}}]}}""")]
    [InlineData("""{"set":{"a":["{{undeclared}}"]}}""")]
    [InlineData("""{"add":{"a":true}}""")]
    [InlineData("""{"set":{"a":1,"a":2}}""")]
    [InlineData("[]")]
    public async Task A_source_with_another_shape_blocks_the_step(string source)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(source);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldNotContain("not known", StringComparison.Ordinal);
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [Theory]
    [InlineData("""{"a":"secret-value"}""")]
    [InlineData("""{"a":null}""")]
    [InlineData("""{"a":{"b":"secret-value"}}""")]
    [InlineData("""{"a":{"b":[]},"a":"secret-value"}""")]
    [InlineData("secret-value")]
    public async Task Installed_settings_with_another_shape_stay_and_are_not_quoted(string installed)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"add":{"a":{"b":[1]}}}""").WithInstalled(installed);

        // Act
        var report = await StepRun.Apply(agent.Step());

        // Assert
        var reason = report.Steps[0].Observed.Reason.ShouldNotBeNull();
        reason.ShouldContain("The installed file", StringComparison.Ordinal);
        reason.ShouldNotContain("secret-value", StringComparison.Ordinal);
        agent.Home.Installed(Target).ShouldBe(installed);
    }
}
