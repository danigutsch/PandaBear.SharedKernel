namespace SharedKernel.Sandbox.Tests.Unit;

/// <summary>Tests what the settings that close access add to the desired entries.</summary>
[Trait(TestTraitNames.CapabilityName, "Sandbox")]
public sealed class AccessPolicyTests : IDisposable
{
    private readonly TemporaryDirectory _home = new();

    [Fact]
    public void The_flags_of_the_configuration_are_desired()
    {
        // Act
        var desired = TestSettings.Build(_home.Path, new SettingsConfiguration { EnableSandbox = true, AutoAllowSandboxedCommands = true, RemoveUndeclaredAccess = true });

        // Assert
        (desired.EnableSandbox, desired.AutoAllowSandboxedCommands, desired.RemoveUndeclaredAccess).ShouldBe((true, true, true));
        desired.DeniedTools.ShouldBeEmpty();
        desired.DenyWrite.ShouldBeEmpty();
        desired.GitConfiguration.ShouldBeEmpty();
    }

    [Fact]
    public void Every_unreadable_path_is_denied_to_the_file_tool()
    {
        // Act
        var desired = TestSettings.Build(_home.Path, new SettingsConfiguration(DenyRead: ["/srv/keys/", "./secret"]) { DenyReadTool = true });

        // Assert
        desired.DeniedTools.ShouldBe(
            ["Read(~/.ssh)", "Read(~/.ssh/**)", "Read(//srv/keys)", "Read(//srv/keys/**)", "Read(./secret)", "Read(./secret/**)"]);
    }

    [UnixFact]
    public void The_hooks_and_the_configuration_of_repositories_are_protected()
    {
        // Arrange
        string[] folders = ["code/first/.git", "code/group/second/.git", "code/group/deep/third/.git", "code/.hidden/.git", "code/plain", "elsewhere/.git"];
        Array.ForEach(folders, folder => Directory.CreateDirectory(Path.Join(_home.Path, folder)));
        File.CreateSymbolicLink(Path.Join(_home.Path, "code/link"), Path.Join(_home.Path, "elsewhere"));
        Directory.CreateSymbolicLink(Path.Join(_home.Path, "code/plain/.git"), Path.Join(_home.Path, "elsewhere/.git"));

        // Act
        var desired = TestSettings.Build(_home.Path, new SettingsConfiguration(DenyWrite: ["./mine"]) { ProtectRepositoriesBelow = "~/code" });

        // Assert
        desired.DenyWrite.ShouldBe(
        [
            "./mine",
            Path.Join(_home.Path, "code/first/.git/hooks"),
            Path.Join(_home.Path, "code/first/.git/config"),
            Path.Join(_home.Path, "code/group/second/.git/hooks"),
            Path.Join(_home.Path, "code/group/second/.git/config"),
        ]);
    }

    [Fact]
    public void A_folder_for_repositories_that_does_not_exist_protects_nothing()
    {
        // Act
        var desired = TestSettings.Build(_home.Path, new SettingsConfiguration { ProtectRepositoriesBelow = "~/absent" });

        // Assert
        desired.DenyWrite.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{ "protectRepositoriesBelow": "code" }""", "$.settings.protectRepositoriesBelow")]
    [InlineData("""{ "protectRepositoriesBelow": "~/../code" }""", "$.settings.protectRepositoriesBelow")]
    [InlineData("""{ "gitConfiguration": { "format": "ssh" } }""", "$.settings.gitConfiguration")]
    [InlineData("""{ "gitConfiguration": { "gpg.format": "a\nb" } }""", "$.settings.gitConfiguration")]
    [InlineData("""{ "gitConfiguration": { "gpg.format": null } }""", "$.settings.gitConfiguration")]
    public async Task An_invalid_value_names_the_JSON_path(string settings, string expected)
    {
        // Arrange
        using var root = ConfigurationRepository.Create($$"""{ "version": 1, "deniedReadPaths": ["~/.ssh"], "settings": {{settings}} }""");

        // Act
        var read = async () => await SandboxConfigurationFile.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_configuration_file_can_hold_every_value()
    {
        // Arrange
        using var root = ConfigurationRepository.Create("""
            { "version": 1, "deniedReadPaths": ["~/.ssh"], "settings": {
              "enableSandbox": true, "autoAllowSandboxedCommands": true, "removeUndeclaredAccess": true, "denyReadTool": true,
              "protectRepositoriesBelow": "~/code", "gitConfiguration": { "gpg.format": "ssh" } } }
            """);

        // Act
        var configuration = await SandboxConfigurationFile.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        var settings = configuration.ShouldNotBeNull().Settings.ShouldNotBeNull();
        (settings.EnableSandbox, settings.AutoAllowSandboxedCommands, settings.RemoveUndeclaredAccess, settings.DenyReadTool).ShouldBe((true, true, true, true));
        settings.ProtectRepositoriesBelow.ShouldBe("~/code");
        settings.GitConfiguration.ShouldNotBeNull()["gpg.format"].ShouldBe("ssh");
        settings.Environment.ShouldBeTrue();
    }

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();
}
