namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the commands that change files of the home directory, and what they take from standard input.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class HomeCommandTests
{
    private const string Files = """ "homeFiles": { "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed" }] } """;
    private const string Client = """ "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" } """;
    private const string Keys = """ "authorizedKeys": { "marker": "# Example v1", "recovery": ".example-recovery" } """;

    private static readonly string Key = SyntheticSshKey.Create();
    private static readonly string Hosts = $$"""{ "version": 1, "hosts": [{ "alias": "private-alias", "ed25519HostKeys": ["{{Key}}"] }] }""";
    private static readonly string Grants = $$"""{ "version": 1, "device": "desk", "authorizedKeys": ["ssh-ed25519 {{Key}} private-comment"] }""";

    [Fact]
    public async Task Home_files_come_from_the_root_or_the_named_directory()
    {
        // Arrange
        using WorkstationHarness harness = new(Files);
        harness.Write("tool.conf", "root");
        harness.Write("assets/tool.conf", "assets");

        // Act
        var plan = await harness.Run("home-files", "plan");
        var fromRoot = await harness.Run("home-files", "apply");
        var content = await File.ReadAllTextAsync(Path.Join(harness.Root, "new/tool.conf"), TestContext.Current.CancellationToken);
        var fromAssets = await harness.Run("home-files", "apply", "--assets", "assets");

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed);
        plan.Output.ShouldBe("home-files: would create new/tool.conf\n");
        fromRoot.ShouldSucceed();
        content.ShouldBe("root");
        fromAssets.Output.ShouldBe("home-files: update new/tool.conf\n", fromAssets.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task An_empty_assets_directory_is_a_parse_error(string assets)
    {
        // Arrange
        using WorkstationHarness harness = new(Files);

        // Act
        var run = await harness.Run("home-files", "plan", "--assets", assets);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("--assets requires a directory path.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_source_that_is_missing_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Files);

        // Act
        var run = await harness.Run("home-files", "apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith("home-files: new/tool.conf: The source tool.conf cannot be read", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_note_about_a_setting_of_the_user_goes_to_the_error_output()
    {
        // Arrange
        using WorkstationHarness harness = new("""
            "homeFiles": {
              "files": [
                { "source": "defaults", "target": "defaults", "kind": "managed" },
                { "source": "reset", "target": "reset", "kind": "managed" },
                { "source": "helper", "target": "helper", "kind": "managed" },
                { "source": "defaults", "target": ".config/git/config", "kind": "git-home" }
              ],
              "git": {
                "recovery": ".example-recovery",
                "defaults": "defaults",
                "identity": "identity",
                "credentials": [{ "address": "https://git.example.invalid", "helper": "helper", "reset": "reset" }]
              }
            }
            """);
        harness.Write(".gitconfig", "[credential]\n\thelper =\n");
        foreach (var name in (string[])["defaults", "reset", "helper"])
        {
            harness.Write(name, "[alias]\n\tst = status\n");
        }

        // Act
        var run = await harness.Run("home-files", "plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldBe("home-files: would create .config/git/config\n");
        run.Error.ShouldStartWith($"home-files: note: {harness.Root}/.gitconfig clears the credential helpers", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task The_hosts_of_standard_input_reach_only_the_files()
    {
        // Arrange
        using WorkstationHarness harness = new(Client) { Input = Hosts };

        // Act
        var run = await harness.Run("ssh-client", "apply");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("ssh-client: create .ssh/example_hosts\nssh-client: create .ssh/example.conf\nssh-client: create .ssh/config\n");
        var pins = await File.ReadAllTextAsync(Path.Join(harness.Root, ".ssh/example_hosts"), TestContext.Current.CancellationToken);
        pins.ShouldEndWith($"\nprivate-alias ssh-ed25519 {Key}\n", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_keys_of_standard_input_reach_only_the_file()
    {
        // Arrange
        using WorkstationHarness harness = new(Keys) { Input = Grants };

        // Act
        var run = await harness.Run("authorized-keys", "apply", "--device", "desk");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("authorized-keys: create .ssh/authorized_keys with 1 declared and 0 other entries\n");
        var published = await File.ReadAllTextAsync(Path.Join(harness.Root, ".ssh/authorized_keys"), TestContext.Current.CancellationToken);
        published.ShouldEndWith($"ssh-ed25519 {Key} private-comment\n", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [Fact]
    public async Task Keys_for_another_device_exit_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Keys) { Input = Grants };

        // Act
        var run = await harness.Run("authorized-keys", "apply", "--device", "other");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The document on standard input is for another device than --device names.");
        Directory.Exists(Path.Join(harness.Root, ".ssh")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("ssh-client plan")]
    [InlineData("authorized-keys plan --device desk")]
    public async Task A_terminal_as_standard_input_exits_2(string commandLine)
    {
        // Arrange
        using WorkstationHarness harness = new(Client + "," + Keys);

        // Act
        var run = await harness.Run(ToolReadme.Arguments(commandLine));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command reads a JSON document from standard input. Pipe it to the command.");
    }

    [Theory]
    [InlineData("ssh-client plan")]
    [InlineData("authorized-keys plan --device desk")]
    public async Task A_document_that_is_not_valid_exits_2_without_a_quote(string commandLine)
    {
        // Arrange
        using WorkstationHarness harness = new(Client + "," + Keys) { Input = """{ "version": 1, "synthetic-secret": "synthetic-secret" }""" };

        // Act
        var run = await harness.Run(ToolReadme.Arguments(commandLine));

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("is not valid JSON of its format. See line 1.", StringComparison.Ordinal);
        run.Error.ShouldNotContain("synthetic", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_over_the_limit_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Client) { Input = new string(' ', (1024 * 1024) + 1) };

        // Act
        var run = await harness.Run("ssh-client", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Standard input is larger than 1 MiB.");
    }

    [Fact]
    public async Task An_account_without_a_home_directory_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(Files) { Home = string.Empty };

        // Act
        var run = await harness.Run("home-files", "plan");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The account has no home directory.");
    }

    [UnixTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Home_files_never_remove_an_installed_host_that_nothing_decides(string mode)
    {
        // Arrange
        const string Installed = """{"domains":["forge.example.test"]}""";
        using WorkstationHarness harness = new(""" "homeFiles": { "files": [{ "source": "agent.json", "target": "new/agent.json", "kind": "json-settings" }] } """);
        harness.Write("agent.json", """{ "set": { "domains": [{ "$host": "missing" }] } }""");
        harness.Write("new/agent.json", Installed);

        // Act
        var run = await harness.Run("home-files", mode);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "home-files: new/agent.json: The list domains would lose \"forge.example.test\", because nothing decides the entry of $host for missing");
        var content = await File.ReadAllTextAsync(Path.Join(harness.Root, "new/agent.json"), TestContext.Current.CancellationToken);
        content.ShouldBe(Installed);
    }
}
