using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the Home Assistant owner and location command through the public tool.</summary>
public sealed class HomeAssistantOnboardingTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task Validates_the_site_before_reading_credentials_or_contacting_the_controller(string mode)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var declaration = Path.Join(root.Path, "synthetic-private-location.yml");
        await File.WriteAllTextAsync(declaration, "version: 1\nendpoint: https://example.invalid\n", TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("home-assistant", mode, "--site", declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("Home Assistant site declaration", StringComparison.Ordinal);
        result.Error.ShouldNotContain("synthetic-private", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("42.34567", "42.34")]
    [InlineData("42.34567", "92.34567")]
    [InlineData("-98.45678", "-181.45678")]
    [InlineData("elevation: 35", "elevation: unknown")]
    [InlineData("US", "usa")]
    [InlineData("America/Chicago", "Unknown/Zone")]
    [InlineData("https://controller.test", "ftp://controller.test/")]
    [InlineData("https://controller.test", "https://private@controller.test/")]
    [InlineData("https://controller.test", "https://controller.test/#fragment")]
    [InlineData("emergency", "PersonalName")]
    [InlineData("OWNER_CREDENTIAL", "SECRET=value")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("42.34567", "4234567")]
    [InlineData("42.34567", "north")]
    [InlineData("US", "U1")]
    [InlineData("https://controller.test", "controller.test")]
    [InlineData("https://controller.test", "https://controller.test/prefix")]
    [InlineData("https://controller.test", "https://controller.test/?private=1")]
    [InlineData("language: en", "language: ~")]
    [InlineData("language: en", "language: en\n  extra: field")]
    [InlineData("  language: en\n", "")]
    [InlineData("owner:", "owner: !tagged")]
    public async Task Invalid_declarations_never_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new HomeAssistantOnboardingFixture();

        // Act
        var data = HomeAssistantOnboardingFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);
        var applied = await fixture.Run("apply", data);

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(2);
        fixture.Http.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absent_site_credential_stops_before_the_first_request()
    {
        // Arrange
        using var fixture = new HomeAssistantOnboardingFixture();

        // Act, Assert
        var applied = await fixture.Run("apply", password: null);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(2);
        fixture.Http.Requests.ShouldBeEmpty();
    }
}
