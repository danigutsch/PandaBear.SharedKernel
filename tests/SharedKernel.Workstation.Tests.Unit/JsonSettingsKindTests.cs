using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using SharedKernel.IO;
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

    [UnixFact]
    public async Task Entries_below_the_runtime_directory_get_its_path()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Home.RuntimeDirectory = agent.Home.Home;
        agent.Declaring("""{"set":{"deny":["{{runtimeDirectory}}",{"$existing":"{{runtimeDirectory}}"},{"$existing":"{{runtimeDirectory}}/missing"}]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["deny"]).ShouldBe([agent.Home.Home, agent.Home.Home]);
    }

    [WindowsFact]
    public async Task On_windows_entries_that_use_the_runtime_directory_are_left_out_with_one_note()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Home.RuntimeDirectory = agent.Home.Home;
        agent.Declaring("""{"set":{"deny":["~/kept","{{runtimeDirectory}}/one",{"$existing":"{{runtimeDirectory}}/two"},{"path":"{{runtimeDirectory}}"}]}}""");
        var step = agent.Step();

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        Texts(JsonNode.Parse(agent.Home.Installed(Target))!["deny"]).ShouldBe(["~/kept"]);
        step.Notes.ShouldBe([$"{Target}: entries of lists that use the variable runtimeDirectory were left out, because Windows has no runtime directory."]);
    }

    [UnixTheory]
    [InlineData(null, "\"{{runtimeDirectory}}/one\"")]
    [InlineData("", "\"{{runtimeDirectory}}/one\"")]
    [InlineData(null, "{\"$existing\":\"{{runtimeDirectory}}/one\"}")]
    [InlineData(null, "{\"path\":\"{{runtimeDirectory}}/one\"}")]
    public async Task An_installed_denial_stays_when_the_runtime_directory_is_missing(string? directory, string entry)
    {
        // Arrange
        const string Installed = """{"deny":["~/kept","/run/user/1234/one"]}""";
        using AgentSettingsScenario agent = new(Kind);
        agent.Home.RuntimeDirectory = directory;
        agent.Declaring($$"""{"set":{"deny":["~/kept",{{entry}}] } }""").WithInstalled(Installed);

        // Act
        var plan = await StepRun.Plan(agent.Step());
        var apply = await StepRun.Apply(agent.Step());

        // Assert
        plan.Kind.ShouldBe(ObservationKind.Blocked);
        plan.Reason.ShouldBe($"{Target}: The template uses the variable runtimeDirectory, which has no value because XDG_RUNTIME_DIR is not set.");
        apply.Steps[0].Observed.Reason.ShouldBe(plan.Reason);
        agent.Home.Installed(Target).ShouldBe(Installed);
    }

    [UnixTheory]
    [InlineData("json-settings", """{"set":{"path":"{{runtimeDirectory}}/one"}}""")]
    [InlineData("template", "{{runtimeDirectory}}/one")]
    public async Task Any_other_use_of_a_missing_runtime_directory_is_refused(string kind, string source)
    {
        // Arrange
        using AgentSettingsScenario agent = new(kind);
        agent.Declaring(source);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe($"{Target}: The template uses the variable runtimeDirectory, which has no value because XDG_RUNTIME_DIR is not set.");
    }

    [UnixTheory]
    [InlineData("relative", "must be an absolute path")]
    [InlineData("/", "must be an absolute path")]
    [InlineData("{home}/", "must be an absolute path")]
    [InlineData("{home}/../home", "must be an absolute path")]
    [InlineData("{home}/./private", "must be an absolute path")]
    [InlineData("{home}//private", "must be an absolute path")]
    [InlineData("{home}/*", "must be an absolute path")]
    [InlineData("{home}/{a}", "must be an absolute path")]
    [InlineData("{home}/a\nb", "must be an absolute path")]
    [InlineData("{home}/missing", "must name a directory that can be read")]
    [InlineData("{home}/file", "must name a directory")]
    [InlineData("{home}/wide", "must name a directory that has the permissions 0700.")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_runtime_directory_that_is_not_the_private_one_of_the_account_refuses_every_file(string directory, string reason)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(directory);
        using AgentSettingsScenario agent = new(Kind);
        agent.Home.WithInstalled("file", string.Empty);
        _ = Directory.CreateDirectory(agent.Home.PathOf("private"), HomeFileModes.OwnerOnlyDirectory);
        _ = Directory.CreateDirectory(agent.Home.PathOf("wide"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupExecute);
        agent.Home.RuntimeDirectory = directory.Replace("{home}", agent.Home.Home, StringComparison.Ordinal);
        agent.Declaring("""{"set":{"model":"example"}}""");

        // Act
        var plan = await StepRun.Plan(agent.Step());
        var apply = await StepRun.Apply(agent.Step());

        // Assert
        plan.Reason.ShouldNotBeNull().ShouldStartWith($"XDG_RUNTIME_DIR {reason}", StringComparison.Ordinal);
        apply.Steps[0].Observed.Reason.ShouldBe(plan.Reason);
        agent.Home.PathOf(Target).ShouldNotExistAsFile();
    }

    /// <summary>Gets whether a directory of another account is not one of this process.</summary>
    public static bool IsNotPrivileged => !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;

    [Fact(Skip = "The test needs an account that does not own the directories of the system, so not root or Windows.", SkipUnless = nameof(IsNotPrivileged))]
    [UnsupportedOSPlatform("windows")]
    public async Task A_runtime_directory_of_another_account_refuses_every_file()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Home.RuntimeDirectory = "/usr";
        agent.Declaring("""{"set":{"model":"example"}}""");

        // Act
        var plan = await StepRun.Plan(agent.Step());

        // Assert
        plan.Reason.ShouldBe("XDG_RUNTIME_DIR must belong to the account.");
        agent.Home.PathOf(Target).ShouldNotExistAsFile();
    }

    [UnixTheory]
    [InlineData("delivered", true)]
    [InlineData("without a receipt", false)]
    [InlineData("edited", false)]
    [InlineData("not in the receipt", false)]
    [InlineData("receipt of others", false)]
    [InlineData("damaged receipt", false)]
    [InlineData("undeclared", false)]
    [InlineData("edited with its old time", false)]
    [InlineData("removed with an empty identity", false)]
    [InlineData("another format", false)]
    [UnsupportedOSPlatform("windows")]
    public async Task With_private_files_a_host_comes_only_from_a_file_as_it_was_delivered(string state, bool isAccepted)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        using PrivateScenario secrets = new() { Home = agent.Home };
        PrivateFile file = new(HostFile, "raw", "service.token");
        _ = await StepRun.Apply(secrets.Step(PrivateScenario.Document("forge.example.test"), state == "without a receipt" ? null : PrivateScenario.Revision, state == "not in the receipt" ? PrivateScenario.Raw : file));
        agent.Home.PrivateFiles = PrivateScenario.Declaration(state switch
        {
            "undeclared" => PrivateScenario.Raw,
            "another format" => new PrivateFile(HostFile, "json-member", "service.token", "token"),
            _ => file,
        });
        switch (state)
        {
            case "edited" or "not in the receipt":
                File.Delete(agent.Home.PathOf(HostFile));
                agent.WithHost("other.example.test");
                break;
            case "edited with its old time":
                await PrivateScenario.RewriteWithOldTime(agent.Home.PathOf(HostFile), "other.example.test");
                break;
            case "removed with an empty identity":
                File.Delete(agent.Home.PathOf(HostFile));
                agent.Home.WithInstalled(PrivateScenario.Receipt, $$"""{"files":{"{{HostFile}}":null } }""");
                break;
            case "receipt of others":
                File.SetUnixFileMode(agent.Home.PathOf(PrivateScenario.Receipt), HomeFileModes.OwnerOnly | UnixFileMode.OtherWrite);
                break;
            case "damaged receipt":
                agent.Home.WithInstalled(PrivateScenario.Receipt, "{}");
                break;
        }

        agent.Declaring(Domains);
        var step = agent.Step();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        Texts(JsonNode.Parse(agent.Home.Installed(Target))!["domains"]).ShouldBe(isAccepted ? ["public.example.test", "forge.example.test"] : ["public.example.test"]);
        step.Notes.ShouldBe(isAccepted ? [] : [$"{Target}: the entry of $host for {HostFile} was left out, because it is no raw file of privateFiles that the receipt lists as delivered and unchanged."]);
    }

    [UnixTheory]
    [InlineData("disposable value")]
    [InlineData("https://forge.example.test")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_delivered_value_that_is_no_host_is_left_out_without_a_quote(string value)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        using PrivateScenario secrets = new() { Home = agent.Home };
        PrivateFile file = new(HostFile, "raw", "service.token");
        _ = await StepRun.Apply(secrets.Step(PrivateScenario.Document(value), PrivateScenario.Revision, file));
        agent.Home.PrivateFiles = PrivateScenario.Declaration(file);
        agent.Declaring(Domains);
        var step = agent.Step();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        Texts(JsonNode.Parse(agent.Home.Installed(Target))!["domains"]).ShouldBe(["public.example.test"]);
        step.Notes.ShouldBe([$"{Target}: the entry of $host for {HostFile} was left out, because the file does not hold one exact DNS name with a dot, and nothing else."]);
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
    [InlineData("""{"set":{"a":[{"$existing":"~/x"}]}}""")]
    [InlineData("""{"set":{"a":[{"$existing":"relative"}]}}""")]
    [InlineData("""{"set":{"a":[{"$host":"example-host","note":1}]}}""")]
    [InlineData("""{"set":{"a":{"$repositories":{"below":"repos"}}}}""")]
    [InlineData("""{"set":{"a":{"$Existing":"/x"}}}""")]
    [InlineData("""{"set":{"a":[{"$HOST":"f","n":1}]}}""")]
    [InlineData("""{"set":{"a":[{" $host ":"f"}]}}""")]
    [InlineData("""{"set":{"a":[{"$host":"../outside"}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"../outside"}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","entries":["../../outside"]}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","depth":0}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"below":"repos","depth":9}}]}}""")]
    [InlineData("""{"set":{"a":[{"$repositories":{"other":"repos"}}]}}""")]
    [InlineData("""{"set":{"a":["{{undeclared}}"]}}""")]
    [InlineData("""{"add":{"a":true}}""")]
    [InlineData("""{"set":{"a":1,"a":2}}""")]
    [InlineData("""{"Set":{"a":1}}""")]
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
    [InlineData("""{"a":{"b":[]} /* secret-value */}""")]
    [InlineData("""{"a":{"b":[]},"c":"secret-value",}""")]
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

    [Theory]
    [InlineData("\ufeff{\"a\":1}")]
    [InlineData("""{"a":"secret-value \ud800"}""")]
    public async Task Installed_settings_that_a_rewrite_would_change_block_the_step(string installed)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"b":1}}""").WithInstalled(installed);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason.ShouldNotBeNull().ShouldNotContain("secret-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Installed_settings_with_invalid_bytes_stay()
    {
        // Arrange
        byte[] installed = [.. """{"a":" """u8.TrimEnd((byte)' '), 0xFF, .. "\"}"u8];
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"b":1}}""").WithInstalled(installed);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("The installed file is not valid UTF-8", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(64, ObservationKind.Changes)]
    [InlineData(65, ObservationKind.Blocked)]
    public async Task Installed_settings_can_be_nested_up_to_a_limit(int depth, ObservationKind expected)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"b":1}}""").WithInstalled("{\"a\":" + new string('[', depth - 1) + new string(']', depth - 1) + "}");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Kind.ShouldBe(expected);
    }

    [Fact]
    public async Task Numbers_keep_their_text_and_names_their_case()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"sandbox":{"enabled":true}}}""").WithInstalled("""{"n":[1.0,1e400,12345678901234567890123],"Sandbox":{"enabled":false}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        settings.ToJsonString().ShouldBe("""{"n":[1.0,1e400,12345678901234567890123],"Sandbox":{"enabled":false},"sandbox":{"enabled":true}}""");
    }

    [Fact]
    public async Task A_declared_value_replaces_an_installed_object()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":true}}""").WithInstalled("""{"a":{"b":1}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        settings.ToJsonString().ShouldBe("""{"a":true}""");
    }

    [Fact]
    public async Task A_declared_object_does_not_replace_an_installed_value()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":{"b":1}}}""").WithInstalled("""{"a":true}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe($"{Target}: The installed file has another kind of value for a than the source. It was not changed.");
    }

    [Fact]
    public async Task Without_entries_a_repository_is_not_searched()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        var outer = agent.Repository("repos/outer");
        _ = agent.Repository("repos/outer/inner");
        agent.Declaring("""{"set":{"allowWrite":[{"$repositories":{"below":"repos","depth":2}}]}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["allowWrite"]).ShouldBe([outer]);
    }

    [SymbolicLinkFact]
    public async Task A_link_in_a_repository_blocks_with_the_name_of_the_repository()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        var repository = agent.Repository("repos/first");
        Directory.CreateSymbolicLink(Path.Join(repository, ".git", "linked"), agent.Home.Home);
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos","entries":[".git/linked"]}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldEndWith("first has a symbolic link at .git/linked, which is not followed.", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public async Task A_link_to_the_searched_directory_blocks_the_step()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository("elsewhere/first");
        Directory.CreateSymbolicLink(agent.Home.PathOf("repos"), agent.Home.PathOf("elsewhere"));
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos"}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("Symbolic links are not followed", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("a*", "a*")]
    [InlineData("a?", "a?")]
    [InlineData("a[1", "a[1")]
    [InlineData("a]", "a]")]
    [InlineData("a{1", "a{1")]
    [InlineData("a}", "a}")]
    [InlineData("a\u001b", "a\\u001B")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_repository_whose_name_would_be_a_pattern_blocks_the_step(string name, string shown)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository($"repos/{name}");
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos"}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain(
            $"repos/{shown} has a control character or one of * ? [ ] {{ }} in its path", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(500, ObservationKind.Changes)]
    [InlineData(501, ObservationKind.Blocked)]
    public async Task The_number_of_repositories_has_a_limit(int count, ObservationKind expected)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        foreach (var number in Enumerable.Range(0, count))
        {
            Directory.CreateDirectory(agent.Home.PathOf($"repos/{number}/.git"));
        }

        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos"}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Kind.ShouldBe(expected);
    }

    [UnixTheory]
    [InlineData("repos", UnixFileMode.GroupWrite)]
    [InlineData("repos/group", UnixFileMode.OtherWrite)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_searched_directory_that_another_account_can_change_blocks_the_step(string directory, UnixFileMode mode)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository("repos/group/first");
        File.SetUnixFileMode(agent.Home.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | mode);
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos","depth":2}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain(
            $"{directory} must belong to the running account or root, and neither its group nor others may write to it.", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("repos/first")]
    [InlineData("repos/other")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_directory_that_another_account_could_turn_into_a_repository_or_back_blocks_the_step(string directory)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository("repos/first");
        Directory.CreateDirectory(agent.Home.PathOf("repos/other"));
        File.SetUnixFileMode(agent.Home.PathOf(directory), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos","entries":[".git/hooks"],"existing":true}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain(
            $"{directory} must belong to the running account or root, and neither its group nor others may write to it.", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_searched_directory_that_cannot_be_listed_blocks_the_step()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository("repos/group/first");
        File.SetUnixFileMode(agent.Home.PathOf("repos/group"), UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos","depth":2}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());
        File.SetUnixFileMode(agent.Home.PathOf("repos/group"), HomeFileModes.OwnerOnlyDirectory);

        // Assert
        observation.Reason.ShouldBe($"{Target}: Access to the path '{agent.Resolved("repos/group")}' is denied.");
    }

    [WindowsFact]
    [SupportedOSPlatform("windows")]
    public async Task On_windows_a_searched_directory_that_another_account_can_change_blocks_the_step()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        _ = agent.Repository("repos/first");
        DirectoryInfo directory = new(agent.Resolved("repos"));
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        directory.SetAccessControl(security);
        agent.Declaring("""{"set":{"denyWrite":[{"$repositories":{"below":"repos"}}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain(
            "repos must be a directory that only the account, administrators, and the system can change.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_that_is_not_absolute_is_refused_with_an_example()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"a":[{"$existing":"~/x"}]}}""");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe(Target + ": The source must have an absolute path for $existing, such as {{home}}/.example.");
    }

    [Fact]
    public async Task Other_names_with_a_dollar_sign_are_members_like_any_other()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"set":{"$schema":"https://example.test/schema.json"}}""");

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        settings.ToJsonString().ShouldBe("""{"$schema":"https://example.test/schema.json"}""");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_file_below_a_directory_that_the_group_can_change_is_refused()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost("forge.example.test");
        File.SetUnixFileMode(Path.GetDirectoryName(agent.Home.PathOf(HostFile))!, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("no other account may write to it", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_file_with_a_second_name_is_refused()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost("forge.example.test");
        File.CreateHardLink(agent.Home.PathOf("second"), agent.Home.PathOf(HostFile));

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("several names (hard links)", StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_of_another_account_is_refused()
    {
        // Arrange
        Action check = static () => InstalledFile.Require(isOwned: false, hasOtherNames: false);

        // Act
        var exception = check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("belongs to another account", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(63, 61, null)]
    [InlineData(64, 1, "must hold one exact DNS name")]
    [InlineData(63, 62, "must hold one exact DNS name")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_host_has_labels_and_a_name_of_limited_length(int label, int last, string? problem)
    {
        // Arrange
        var full = new string('a', 63);
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).WithHost($"{new string('a', label)}.{full}.{full}.{new string('b', last)}");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        var reason = observation.Reason ?? string.Empty;
        reason.ShouldContain(problem ?? string.Empty, StringComparison.Ordinal);
        observation.Kind.ShouldBe(problem is null ? ObservationKind.Changes : ObservationKind.Blocked);
    }

    [WindowsFact]
    public async Task On_windows_a_host_file_with_inherited_access_is_refused()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains).Home.WithInstalled(HostFile, "forge.example.test");

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldBe($"{Target}: {HostFile} must give no other account access.");
    }

    [WindowsFact]
    public async Task On_windows_a_private_host_file_adds_its_host()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Domains);
        PrivateWrite file = new(EngineFileAccess.Current(), new HomeDescent(agent.Home.Home, RepositoryPath.Parse(HostFile), AllowsGroupWrite: false));
        await file.Apply(null, "forge.example.test"u8.ToArray(), TestContext.Current.CancellationToken);

        // Act
        var settings = await agent.ApplyJson();

        // Assert
        Texts(settings["domains"]).ShouldBe(["public.example.test", "forge.example.test"]);
    }
}
