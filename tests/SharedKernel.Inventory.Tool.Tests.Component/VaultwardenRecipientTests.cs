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
        using var f = new VaultwardenFixture();
        var result = await f.Run(verb, inventory: Path.Join(f.Directory, "absent.yaml"));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("recipient check", StringComparison.Ordinal);
        f.StoreReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_encrypted_file_that_the_policy_does_not_cover_stops_the_run_before_any_read_or_request()
    {
        using var f = new VaultwardenFixture();
        var inventory = Path.Join(f.Directory, "authentik.yaml");
        File.Copy(Path.Join(Samples, "authentik.yaml"), inventory);
        var result = await f.Run("apply", inventory: inventory);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("recipient check", StringComparison.Ordinal);
        f.StoreReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_satisfied_policy_lets_the_run_continue()
    {
        using var f = new VaultwardenFixture();
        var inventory = Path.Join(f.Directory, "authentik.yaml");
        File.Copy(Path.Join(Samples, "authentik.yaml"), inventory);
        File.Copy(Path.Join(Samples, "authentik-lab.sops.yaml"), Path.Join(f.Directory, "authentik-lab.sops.yaml"));
        var result = await f.Run("apply", inventory: inventory);
        result.ExitCode.ShouldBe(0);
        f.StoreReads.ShouldBeGreaterThan(0);
        f.Server.Requests.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Reading_a_value_without_an_age_identity_is_refused()
    {
        var read = await VaultwardenStore.Read(Path.GetTempPath(), Secrets.SecretRef.Create("app.sops.yaml#vault.alpha").Value, null, TestContext.Current.CancellationToken);
        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Reading_a_value_with_an_unusable_age_identity_is_refused()
    {
        using var directory = new TemporaryDirectory();
        var read = await VaultwardenStore.Read(directory.Path, Secrets.SecretRef.Create("app.sops.yaml#vault.alpha").Value, Path.Join(directory.Path, "absent.age"), TestContext.Current.CancellationToken);
        read.IsFailure.ShouldBeTrue();
    }
}
