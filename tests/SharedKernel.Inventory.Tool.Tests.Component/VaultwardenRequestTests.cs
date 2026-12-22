namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the exact JSON that the server receives: every property name, null and constant, because the server rejects or misreads a body that differs by one name.</summary>
public sealed class VaultwardenRequestTests
{
    [Fact]
    public async Task The_registration_requests_carry_exactly_the_documented_properties()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var prelogin = f.Server.Bodies.First(static item => item.Line == "POST identity/accounts/prelogin").Body;
        prelogin.ToJsonString().ShouldBe("""{"email":"sync@example.test"}""");
        var verification = f.Server.Bodies.First(static item => item.Line == "POST identity/accounts/register/send-verification-email").Body;
        verification.ToJsonString().ShouldBe("""{"email":"sync@example.test","name":"Sync","receiveMarketingEmails":false}""");
        var finish = f.Server.Bodies.First(static item => item.Line == "POST identity/accounts/register/finish").Body;
        VaultwardenSites.Names(finish).ShouldBe("email,emailVerificationToken,kdf,kdfIterations,kdfMemory,kdfParallelism,masterPasswordHash,masterPasswordHint,name,userAsymmetricKeys,userSymmetricKey");
        (finish["email"]!.GetValue<string>(), finish["name"]!.GetValue<string>(), finish["emailVerificationToken"]!.GetValue<string>()).ShouldBe(("sync@example.test", "Sync", "fixture-verification-token"));
        (finish["kdf"]!.GetValue<int>(), finish["kdfIterations"]!.GetValue<int>(), finish["kdfMemory"]!.GetValue<int>(), finish["kdfParallelism"]!.GetValue<int>()).ShouldBe((1, 2, 16, 1));
        finish["masterPasswordHint"].ShouldBeNull();
        finish["userSymmetricKey"]!.GetValue<string>().ShouldStartWith("2.", StringComparison.Ordinal);
        VaultwardenSites.Names(finish["userAsymmetricKeys"]!).ShouldBe("encryptedPrivateKey,publicKey");
        finish["userAsymmetricKeys"]!["encryptedPrivateKey"]!.GetValue<string>().ShouldStartWith("2.", StringComparison.Ordinal);
        Convert.FromBase64String(finish["userAsymmetricKeys"]!["publicKey"]!.GetValue<string>()).Length.ShouldBeGreaterThan(200);
    }

    [Fact]
    public async Task A_password_based_account_announces_no_memory_or_parallelism()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration.Replace("kdf: {type: argon2id, iterations: 2, memoryMiB: 16, parallelism: 1}", "kdf: {type: pbkdf2, iterations: 600000}", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        var finish = f.Server.Bodies.First(static item => item.Line == "POST identity/accounts/register/finish").Body;
        (finish["kdf"]!.GetValue<int>(), finish["kdfIterations"]!.GetValue<int>()).ShouldBe((0, 600000));
        finish["kdfMemory"].ShouldBeNull();
        finish["kdfParallelism"].ShouldBeNull();
        finish.AsObject().ContainsKey("kdfMemory").ShouldBeTrue();
    }

    [Fact]
    public async Task The_organization_collection_and_item_requests_carry_exactly_the_documented_properties()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var organization = f.Server.Bodies.First(static item => item.Line == "POST api/organizations").Body;
        VaultwardenSites.Names(organization).ShouldBe("billingEmail,collectionName,key,keys,name,planType");
        (organization["name"]!.GetValue<string>(), organization["billingEmail"]!.GetValue<string>(), organization["planType"]!.GetValue<int>()).ShouldBe(("Home", "sync@example.test", 0));
        organization["key"]!.GetValue<string>().ShouldStartWith("4.", StringComparison.Ordinal);
        VaultwardenSites.Names(organization["keys"]!).ShouldBe("encryptedPrivateKey,publicKey");
        var userId = f.Server.Account!["id"]!.GetValue<string>();
        var created = f.Server.Bodies.Where(static item => item.Line == "POST api/ciphers/create").Select(static item => item.Body).ToList();
        created.Count.ShouldBe(2);
        foreach (var body in created)
        {
            VaultwardenSites.Names(body).ShouldBe("cipher,collectionIds");
            body["collectionIds"]!.ToJsonString().ShouldBe($"[\"{f.Server.CollectionId}\"]");
            body["cipher"]!["encryptedFor"]!.GetValue<string>().ShouldBe(userId);
            body["cipher"]!["organizationId"]!.GetValue<string>().ShouldBe(f.Server.OrganizationId);
        }

        var applyRun = await f.Run("apply", VaultwardenFixture.Declaration.Replace("collection: Shared", "collection: Other", StringComparison.Ordinal));
        applyRun.ShouldNotLeakSecrets();
        var collection = f.Server.Bodies.Last(item => item.Line == $"POST api/organizations/{f.Server.OrganizationId}/collections").Body;
        VaultwardenSites.Names(collection).ShouldBe("externalId,groups,name,users");
        collection["name"]!.GetValue<string>().ShouldStartWith("2.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_sends_the_merged_item_to_the_admin_endpoint_with_the_account_as_encryptor()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var applyRun = await f.Run("apply", VaultwardenFixture.Declaration.Replace("username: svc", "username: svc2", StringComparison.Ordinal));
        applyRun.ShouldNotLeakSecrets();
        var update = f.Server.Bodies.Where(static item => item.Line.StartsWith("PUT api/ciphers/", StringComparison.Ordinal) && item.Line.EndsWith("/admin", StringComparison.Ordinal)).ShouldHaveSingleItem().Body;
        update["encryptedFor"]!.GetValue<string>().ShouldBe(f.Server.Account!["id"]!.GetValue<string>());
        using var key = f.OrganizationKey();
        VaultwardenFixture.Text(update["login"]!["username"], key).ShouldBe("svc2");
    }

    [Theory]
    [InlineData("", "sharedkernel-vault-sync")]
    [InlineData("deviceId: my-device.01_x\n", "my-device.01_x")]
    public async Task Every_sign_in_names_the_declared_device_or_the_default(string line, string expected)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applied = await f.Run("apply", line + VaultwardenFixture.Declaration);
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Server.DeviceIds.ShouldBe([expected]);
    }

    [Fact]
    public async Task Every_request_goes_to_the_declared_origin_whatever_path_the_endpoint_ends_with()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("apply", VaultwardenFixture.Declaration.Replace("https://vault.example.test", "https://vault.example.test:8443/", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Origins.ShouldBe(["https://vault.example.test:8443"]);
    }
}
