namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a credential which only the credentials document supplies reaches every command that reads it.</summary>
public sealed class CredentialsDocumentTests
{
    [Fact]
    public async Task Forgejo_smoke_store_proofs_use_the_bearer_from_the_credentials_document()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.ThroughCustody = true;
        using var store = new CustodyStore();
        store.Write("secrets/smoke.sops.yaml", $"smoke:\n  admin: {ForgejoSmokeFixture.AdminPassword}\n  client: {ForgejoSmokeFixture.ClientSecret}\n  store: {FakeStoreProofStore.Bearer}\n");
        var prepared = await store.Prepare("""
            version: 1
            credentials:
              ADMIN_REF:
                secret: secrets/smoke.sops.yaml#smoke.admin
              SSO_SECRET_REF:
                secret: secrets/smoke.sops.yaml#smoke.client
              STORE_REF:
                secret: secrets/smoke.sops.yaml#smoke.store
            """);
        using var scope = prepared.Enter();

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Store.Requests.Select(static r => r.Authorization).Distinct().ShouldHaveSingleItem().ShouldBe("Bearer " + FakeStoreProofStore.Bearer);
    }

    [Fact]
    public async Task Recovery_verify_uses_the_vault_key_from_the_credentials_document()
    {
        // Arrange
        using var f = new RecoveryFixture { ThroughCustody = true };
        using var store = new CustodyStore();
        store.Write("secrets/recovery.sops.yaml", $"recovery:\n  apiKey: {FakeRecoveryVault.ApiKey}\n");
        var prepared = await store.Prepare("version: 1\ncredentials:\n  TEST_API_KEY_REF:\n    secret: secrets/recovery.sops.yaml#recovery.apiKey\n");
        using var scope = prepared.Enter();

        // Act
        var result = await f.Run("vaultwarden");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("secrets/recovery.sops.yaml#recovery.apiKey");
    }

    [Fact]
    public async Task Vaultwarden_sync_uses_the_master_password_from_the_credentials_document()
    {
        // Arrange
        using var f = new VaultwardenFixture { ThroughCustody = true };
        using var store = new CustodyStore();
        store.Write("secrets/vault.sops.yaml", $"vault:\n  master: {VaultwardenFixture.MasterPassword}\n");
        var prepared = await store.Prepare("version: 1\ncredentials:\n  MASTER_REF:\n    secret: secrets/vault.sops.yaml#vault.master\n");
        using var scope = prepared.Enter();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("secrets/vault.sops.yaml#vault.master");
    }
}
