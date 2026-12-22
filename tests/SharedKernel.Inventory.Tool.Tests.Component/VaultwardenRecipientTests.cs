namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a named site inventory is checked before any encrypted value is read or any request is sent.</summary>
public sealed class VaultwardenRecipientTests
{
    private static readonly string Samples = Path.Join(AppContext.BaseDirectory, "Sites");

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task An_unreadable_inventory_stops_every_verb_before_any_read_or_request(string verb)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run(verb, inventory: Path.Join(f.Directory, "absent.yaml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldRefuseForRecipientCheck(f);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_encrypted_file_that_the_policy_does_not_cover_stops_the_run_before_any_read_or_request()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var inventory = Path.Join(f.Directory, "authentik.yaml");
        File.Copy(Path.Join(Samples, "authentik.yaml"), inventory);

        // Act
        var result = await f.Run("apply", inventory: inventory);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldRefuseForRecipientCheck(f);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_satisfied_policy_lets_the_run_continue()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var inventory = Path.Join(f.Directory, "authentik.yaml");
        File.Copy(Path.Join(Samples, "authentik.yaml"), inventory);
        File.Copy(Path.Join(Samples, "authentik-lab.sops.yaml"), Path.Join(f.Directory, "authentik-lab.sops.yaml"));

        // Act
        var result = await f.Run("apply", inventory: inventory);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0);
        f.StoreReads.ShouldBeGreaterThan(0);
        f.Server.Requests.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Reading_a_value_without_an_age_identity_is_refused()
    {
        // Act
        var read = await VaultwardenStore.Read(Path.GetTempPath(), Secrets.SecretRef.Create("app.sops.yaml#vault.alpha").Value, null, TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Reading_a_value_with_an_unusable_age_identity_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        var read = await VaultwardenStore.Read(directory.Path, Secrets.SecretRef.Create("app.sops.yaml#vault.alpha").Value, Path.Join(directory.Path, "absent.age"), TestContext.Current.CancellationToken);

        // Assert
        read.IsFailure.ShouldBeTrue();
    }
}
