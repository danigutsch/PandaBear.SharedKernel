using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what the kind <c>codex-settings</c> replaces in a TOML file, and that everything else stays.</summary>
[Trait(TestTraitNames.CapabilityName, "AgentSettings")]
public sealed class CodexSettingsKindTests
{
    private const string Kind = "codex-settings";

    private const string Source = """
        {
          "sandbox_mode": "workspace-write",
          "approval_policy": "on-request",
          "shell_environment_policy": { "ignore_default_excludes": false },
          "sandbox_workspace_write": { "network_access": true, "writable_roots": ["/srv/work"] }
        }
        """;

    private const string Scalars = "sandbox_mode = \"workspace-write\"\napproval_policy = \"on-request\"\n";

    private const string Tables =
        "[shell_environment_policy]\nignore_default_excludes = false\n\n[sandbox_workspace_write]\nnetwork_access = true\nwritable_roots = [\"/srv/work\"]\n";

    [Fact]
    public async Task A_missing_file_gets_only_the_declared_settings()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe(Scalars + "\n" + Tables);
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Fact]
    public async Task Declared_settings_are_replaced_everywhere_and_all_other_text_stays()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled("""
            # mine
            model = "model-a" # why
            sandbox_mode = "read-only"
            approval_policy = "never"
            [shell_environment_policy]
            inherit = "all"
            [sandbox_workspace_write]
            writable_roots = [
              "/stale", # ] not the end
            ]
            [projects."/project"]
            trust_level = "trusted"
            [hooks.state."hook:0"]
            trusted_hash = "sha256:abc"
            [profiles."name.with.dots"]
            model = "model-b"
            approval_policy = "never"
            [profiles."name.with.dots".sandbox_workspace_write]
            network_access = false

            """.ReplaceLineEndings("\n"));

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe(Scalars + """
            # mine
            model = "model-a" # why
            [projects."/project"]
            trust_level = "trusted"
            [hooks.state."hook:0"]
            trusted_hash = "sha256:abc"
            [profiles."name.with.dots"]
            model = "model-b"

            """.ReplaceLineEndings("\n") + "\n" + Tables);
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Theory]
    [InlineData("\"sandbox_mode\" = \"danger-full-access\"\n")]
    [InlineData("'sandbox_mode' = 'danger-full-access'\n")]
    [InlineData("sandbox_workspace_write.network_access = false\n")]
    [InlineData("sandbox_workspace_write = { network_access = false }\n")]
    [InlineData("[ sandbox_workspace_write ] # mine\nnetwork_access = false\n")]
    [InlineData("[[sandbox_workspace_write]]\nnetwork_access = false\n")]
    [InlineData("profiles.a.sandbox_mode = \"danger-full-access\"\n")]
    [InlineData("[profiles]\na.sandbox_mode = \"danger-full-access\"\n")]
    [InlineData("[profiles.a.sandbox_workspace_write.nested]\nx = 1\n")]
    [InlineData("[[profiles.a.sandbox_workspace_write]]\nnetwork_access = false\n")]
    [InlineData("sandbox_mode = \"workspace-write\"\nsandbox_mode = \"danger-full-access\"\n")]
    [InlineData("[sandbox_workspace_write.nested]\nx = 1\n[sandbox_workspace_write]\nnetwork_access = false\n")]
    [InlineData("[profiles.a]\n\"approval_policy\" = '''\nnever\n'''\n")]
    public async Task Every_spelling_of_a_declared_setting_is_removed(string installed)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled(installed);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldNotContain("danger-full-access", StringComparison.Ordinal);
        settings.ShouldNotContain("never", StringComparison.Ordinal);
        settings.ShouldNotContain("nested", StringComparison.Ordinal);
        settings.ShouldNotContain("network_access = false", StringComparison.Ordinal);
        settings.ShouldEndWith(Tables, StringComparison.Ordinal);
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Theory]
    [InlineData("text = \"\"\"\nsandbox_mode = \"no\"\n[profiles.a]\nquote \\\"\"\"\"\"\n")]
    [InlineData("text = '''\nsandbox_mode = 'no'\n''''\n")]
    [InlineData("a = -1.5e+3 # mine\nb = 2026-01-02T03:04:05.6+07:00\nc = 2026-01-02\ne = +inf\t\nd = 2026-01-02 # mine\n")]
    [InlineData("list = [ # sandbox_mode = 1\n  { sandbox_mode = 1 },\n  \"]\", ']',\n]\n")]
    [InlineData("[other]\nsandbox_mode = \"no\"\n")]
    [InlineData("[projects.\"C:\\\\users\\\\example\"]\ntrust_level = \"trusted\"\n")]
    [InlineData("[projects.\"/caf\u00e9\"]\nlevel = 2026-01-02 03:04:05\n")]
    public async Task Text_that_only_looks_like_a_declared_setting_stays(string installed)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled(installed);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe(Scalars + installed + "\n" + Tables);
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Fact]
    public async Task Right_settings_in_another_place_keep_every_byte()
    {
        // Arrange
        const string installed =
            "\n  approval_policy   = \"on-request\"\nsandbox_mode=\"workspace-write\" # mine\n" + Tables + "\n[projects.\"/added\"]\ntrust_level = \"trusted\"";
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled(installed);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe(installed);
    }

    [Fact]
    public async Task Line_endings_and_a_byte_order_mark_stay()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"a":true,"t":{"b":1}}""").WithInstalled("\ufeffmodel = \"x\"\r\n");

        // Act
        _ = await agent.Apply();

        // Assert
        var bytes = await File.ReadAllBytesAsync(agent.Home.PathOf(AgentSettingsScenario.Target), TestContext.Current.CancellationToken);
        System.Text.Encoding.UTF8.GetString(bytes).ShouldBe("\ufeffa = true\r\nmodel = \"x\"\r\n\r\n[t]\r\nb = 1\r\n");
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [SymbolicLinkFact]
    public async Task Writable_roots_are_the_repositories_that_are_not_excluded()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        var plain = agent.Repository("repos/plain");
        var excluded = agent.Repository("repos/excluded");
        _ = agent.Repository("repos/.hidden");
        _ = agent.Repository("repos/group/nested");
        Directory.CreateSymbolicLink(agent.Home.PathOf("repos/innocent"), excluded);
        agent.Home.WithInstalled("repos/linked/.git", "gitdir: /elsewhere");
        agent.Declaring("""{"t":{"writable_roots":[{"$repositories":{"below":"{{repositories}}","except":["excluded"]}}]}}""");

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe($"[t]\nwritable_roots = [\"{plain.Replace("\\", "\\\\", StringComparison.Ordinal)}\"]\n");
    }

    [Fact]
    public async Task Special_characters_are_escaped()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring("""{"a":"q\" b\\ n\n d\u007f \ud83d\ude00 \u00e9","n":-1.5}""");

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe("a = \"q\\\" b\\\\ n\\u000A d\\u007F \U0001F600 \u00e9\"\nn = -1.5\n");
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Theory]
    [InlineData("\\u2028", "\\u2028")]
    [InlineData("\\u2029", "\\u2029")]
    [InlineData("\\u0085", "\\u0085")]
    public async Task A_line_separator_in_a_declared_text_stays_in_the_text(string declared, string written)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring($$"""{"a":"x{{declared}}y"}""").WithInstalled("b = 1\r\n");

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe($"a = \"x{written}y\"\r\nb = 1\r\n");
        await StepRun.ShouldBeSatisfied(agent.Step());
    }

    [Theory]
    [InlineData("a = \n", 1)]
    [InlineData("ok = 1\na = \"secret-value\n", 2)]
    [InlineData("a = \"secret-value\\\nb = \"1\n", 1)]
    [InlineData("a = \"\"\"secret-value\n", 1)]
    [InlineData("a = [1,\n2\n", 1)]
    [InlineData("a = 1]\n", 1)]
    [InlineData("secret-value\n", 1)]
    [InlineData("= 1\n", 1)]
    [InlineData("[a\n", 1)]
    [InlineData("[[a]\n", 1)]
    [InlineData("[a] secret-value\n", 1)]
    [InlineData("\n\"sandbox\\u005fmode\" = \"secret-value\"\n", 2)]
    [InlineData("\"sandbox\\x5fmode\" = \"secret-value\"\n", 1)]
    [InlineData("\"sandbox\\U0000005fmode\" = \"secret-value\"\n", 1)]
    [InlineData("[[a] ]\n", 1)]
    [InlineData("\"\"\"secret-value\"\"\" = 1\n", 1)]
    [InlineData("a = [1}\n", 1)]
    [InlineData("a = 1 2\n", 1)]
    [InlineData("a = \"b\"[\nsandbox_mode = \"secret-value\"\n]\n", 1)]
    [InlineData("a = 1,[\nsandbox_mode = \"secret-value\"\n]\n", 1)]
    [InlineData("a = [1]{\nsandbox_mode = \"secret-value\"\n}\n", 1)]
    [InlineData("sandbox_mode = 1,\n", 1)]
    [InlineData("sandbox_mode = \"b\"c\n", 1)]
    [InlineData("a = 2026-01-02 03:04:05 6\n", 1)]
    [InlineData("a = 1\u0001\n", 1)]
    [InlineData("a = 1 # secret-value\u007f\n", 1)]
    [InlineData("ok = 1\n# mine\rsandbox_mode = \"secret-value\"\n", 2)]
    [InlineData("a = 1\r", 1)]
    [InlineData("profiles = { a = { sandbox_mode = \"secret-value\" } }\n", 1)]
    [InlineData("[profiles]\na = { sandbox_mode = \"secret-value\" }\n", 2)]
    [InlineData("[[profiles]]\nsandbox_mode = \"secret-value\"\n", 1)]
    [InlineData("[[profiles.a]]\nsandbox_mode = \"secret-value\"\n", 1)]
    public async Task A_file_that_cannot_be_read_for_certain_stays_and_is_not_quoted(string installed, int line)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled(installed);

        // Act
        var report = await StepRun.Apply(agent.Step());

        // Assert
        var reason = report.Steps[0].Observed.Reason.ShouldNotBeNull();
        reason.ShouldContain($"line {line} of the installed file", StringComparison.Ordinal);
        reason.ShouldNotContain("secret-value", StringComparison.Ordinal);
        agent.Home.Installed(AgentSettingsScenario.Target).ShouldBe(installed);
    }

    [Theory]
    [InlineData("""{"a":null}""")]
    [InlineData("""{"a":{"b":{"c":1}}}""")]
    [InlineData("""{"a":[{"b":1}]}""")]
    [InlineData("""{"a b":1}""")]
    [InlineData("""{"a":{"":1}}""")]
    [InlineData("""{"profiles":{}}""")]
    [InlineData("{}")]
    public async Task A_source_that_does_not_fit_the_format_blocks_the_step(string source)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(source);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldContain("The source", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_of_a_profile_is_a_target_like_any_other()
    {
        // Arrange
        const string target = ".codex/example.config.toml";
        using AgentSettingsScenario agent = new(Kind, target);
        agent.Declaring("""{"approval_policy":"on-request"}""").WithInstalled("model = \"x\"\napproval_policy = \"never\"\n");

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldBe("approval_policy = \"on-request\"\nmodel = \"x\"\n");
    }

    [Fact]
    public async Task A_plan_changes_nothing()
    {
        // Arrange
        const string installed = "sandbox_mode = \"read-only\"\n";
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source).WithInstalled(installed);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Descriptions().ShouldBe([$"update {AgentSettingsScenario.Target}"]);
        agent.Home.Installed(AgentSettingsScenario.Target).ShouldBe(installed);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_settings_are_for_the_owner_only()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Kind);
        agent.Declaring(Source);
        agent.Home.WithInstalled(AgentSettingsScenario.Target, "model = 1\n", HomeFileModes.OwnerOnly | UnixFileMode.GroupRead);

        // Act
        _ = await agent.Apply();

        // Assert
        agent.Home.ModeOf(AgentSettingsScenario.Target).ShouldBe(HomeFileModes.OwnerOnly);
    }
}
