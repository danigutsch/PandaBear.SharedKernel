namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the new declaration sections are optional, exact and validated completely before any credential or request.</summary>
public sealed class HomeAssistantConfigDeclarationTests
{
    [Theory]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: ftp://ha.example.test/")]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: https://user@ha.example.test/")]
    [InlineData("configuration:\n  directory: ha-config\n  ingress: https://ha.example.test/?a=b")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: \"# same\"\n  endMarker: \"# same\"")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: not a comment")]
    [InlineData("configuration:\n  directory: ha-config\n  beginMarker: \"# a\"\n  endMarker: \"# a b\"")]
    [InlineData("configuration:\n  directory: ha-config\n  unknown: x")]
    [InlineData("configuration:\n  ingress: https://ha.example.test/")]
    public async Task An_unusable_section_is_refused_before_any_credential_is_read_or_request_is_sent(string section)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("config", "check", f.Declaration(null, null, section));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ShouldRejectTheDeclaration();
        f.SecretReads.ShouldBeEmpty();
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_command_needs_its_own_section_and_a_declaration_without_it_stays_valid()
    {
        // Act
        using var f = new HomeAssistantApplianceFixture();

        // Assert
        foreach (var group in new[] { "config", "backup-target", "restore" })
        {
            var result = await f.Run(group, group == "config" ? "check" : group == "restore" ? "confirm" : "plan", f.Declaration(), false, group == "restore" ? ["abc12345"] : group == "backup-target" ? ["--live", "x"] : []);
            result.ShouldNotLeakSecrets();
            result.ShouldHaveRevokedEveryGrant();
            result.ShouldRejectTheDeclaration();
        }

        var planRun = await f.Run("accounts", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(0);
        f.Appliance.Requests.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Markers_and_the_directory_are_read_from_the_declaration_relative_to_its_folder()
    {
        // Arrange
        using var f = await HomeAssistantApplianceFixture.WithConfigurationFiles();
        var section = "configuration:\n  directory: ./ha-config/../ha-config\n  beginMarker: \"# >>> begin here\"\n  endMarker: \"# <<< end here\"";
        var output = f.Scratch("staged.yaml");

        // Act
        var result = await f.Run("config", "stage", f.Declaration(null, null, section), false, "--output", output, "--http-settings-output", f.Scratch("http.json"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        var staged = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        staged.ShouldContain("# >>> begin here", StringComparison.Ordinal);
        staged.ShouldContain("# <<< end here", StringComparison.Ordinal);
    }
}
