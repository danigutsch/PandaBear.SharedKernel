using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the whole lane: plan changes nothing, apply registers, creates and reads back, a second apply changes nothing, and the server only ever holds ciphertext.</summary>
public sealed class VaultwardenSyncTests
{
    [Fact]
    public async Task Plan_on_a_fresh_server_reports_pending_work_and_sends_only_reads_and_the_sign_in_probe()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("PENDING account", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Registrations.ShouldBe(0);
    }

    [Fact]
    public async Task Apply_registers_the_account_creates_the_organization_and_collection_and_the_items_then_confirms_by_reading_back()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("CONVERGED account registered", StringComparison.Ordinal);
        result.Output.ShouldContain("CONVERGED organization 'Home' created", StringComparison.Ordinal);
        result.Output.ShouldContain("PENDING item 'alpha token': create", StringComparison.Ordinal);
        result.Output.ShouldContain("CONVERGED every declared item matches after a fresh read", StringComparison.Ordinal);
        f.Server.Registrations.ShouldBe(1);
        f.Server.Ciphers.Count.ShouldBe(2);
    }

    [Fact]
    public async Task The_server_holds_only_ciphertext_and_the_declared_values_open_with_the_organization_key()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        // WHY: Ciphertext is random base64, so short letters occur in it by chance. A space or a hyphen never does: such a text can only appear if it was not encrypted.
        var declaration = VaultwardenFixture.Declaration
            .Replace("username: svc", "username: svc login", StringComparison.Ordinal)
            .Replace("collection: Shared", "collection: Shared logins", StringComparison.Ordinal);

        // Act, Assert
        var applied = await f.Run("apply", declaration);
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        var everything = f.Server.Account!.ToJsonString() + string.Concat(f.Server.Ciphers.Select(static item => item.ToJsonString())) + string.Concat(f.Server.CollectionNames);
        foreach (var plaintext in new[] { VaultwardenFixture.MasterPassword, VaultwardenFixture.AlphaValue, VaultwardenFixture.BetaValue, "alpha token", "beta login", "svc login", "beta.example.test", "Shared logins" })
        {
            everything.ShouldNotContain(plaintext, StringComparison.Ordinal);
        }

        using var key = f.OrganizationKey();
        var login = f.Server.Ciphers.Where(item => item["type"]!.GetValue<int>() == 1).ToList().ShouldHaveSingleItem();
        VaultwardenFixture.Text(login["name"], key).ShouldBe("beta login");
        VaultwardenFixture.Text(login["login"]!["password"], key).ShouldBe(VaultwardenFixture.BetaValue);
        VaultwardenFixture.Text(login["login"]!["username"], key).ShouldBe("svc login");
        VaultwardenFixture.Text(login["login"]!["uris"]![0]!["uri"], key).ShouldBe("https://beta.example.test");
        var note = f.Server.Ciphers.Where(item => item["type"]!.GetValue<int>() == 2).ToList().ShouldHaveSingleItem();
        VaultwardenFixture.Text(note["fields"]![0]!["value"], key).ShouldBe(VaultwardenFixture.AlphaValue);
        note["fields"]![0]!["type"]!.GetValue<int>().ShouldBe(1);
        VaultwardenFixture.Text(JsonValue.Create(f.Server.CollectionNames.ToList().ShouldHaveSingleItem()), key).ShouldBe("Shared logins");
    }

    [Fact]
    public async Task The_organization_key_is_wrapped_to_the_account_and_every_write_names_the_writing_account()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.WrappedOrganizationKey!.ShouldStartWith("4.", StringComparison.Ordinal);
        foreach (var cipher in f.Server.Ciphers)
        {
            cipher["encryptedFor"]!.GetValue<string>().ShouldBe(f.Server.Account!["id"]!.GetValue<string>());
            cipher["organizationId"]!.GetValue<string>().ShouldBe(f.Server.OrganizationId!);
        }
    }

    [Fact]
    public async Task A_second_apply_changes_nothing_and_verify_agrees()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Writes.Clear();
        var again = await f.Run("apply");
        again.ShouldNotLeakSecrets();
        again.ShouldNotHaveWrittenUnlessApplying();
        again.ExitCode.ShouldBe(0, again.Output);
        again.Output.ShouldContain("OK item 'alpha token'", StringComparison.Ordinal);
        again.Output.ShouldContain("OK item 'beta login'", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
        var planned = await f.Run("plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldNotContain("PENDING", StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_changed_value_changes_exactly_one_item_with_one_write()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Writes.Clear();
        f.Stored["app.sops.yaml#vault.beta"] = "beta-rotated-value";
        var plan = await f.Run("plan");
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("PENDING item 'beta login': update value", StringComparison.Ordinal);
        plan.Output.ShouldContain("OK item 'alpha token'", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        var drifted = await f.Run("verify");
        drifted.ShouldNotLeakSecrets();
        drifted.ShouldNotHaveWrittenUnlessApplying();
        drifted.ExitCode.ShouldBe(1);
        var reapplied = await f.Run("apply");
        reapplied.ShouldNotLeakSecrets();
        reapplied.ShouldNotHaveWrittenUnlessApplying();
        reapplied.ExitCode.ShouldBe(0);
        f.Server.Writes.Count(static line => line.Contains("PUT", StringComparison.Ordinal)).ShouldBe(1);
        f.Server.Writes.Count.ShouldBe(1);
        using var key = f.OrganizationKey();
        var login = f.Server.Ciphers.Where(item => item["type"]!.GetValue<int>() == 1).ToList().ShouldHaveSingleItem();
        VaultwardenFixture.Text(login["login"]!["password"], key).ShouldBe("beta-rotated-value");
    }

    [Fact]
    public async Task Verify_on_a_converged_server_exits_zero_and_on_a_fresh_server_exits_one()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var drifted = await f.Run("verify");
        drifted.ShouldNotLeakSecrets();
        drifted.ShouldNotHaveWrittenUnlessApplying();
        drifted.ExitCode.ShouldBe(1);
        var reapplied = await f.Run("apply");
        reapplied.ShouldNotLeakSecrets();
        reapplied.ShouldNotHaveWrittenUnlessApplying();
        reapplied.ExitCode.ShouldBe(0);
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_account_that_already_exists_signs_in_without_registering()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Writes.Clear();
        f.Server.OrganizationRole = 4;
        var declaration = VaultwardenFixture.Declaration.Replace("register: true", "register: false", StringComparison.Ordinal).Replace("create: true", "create: false", StringComparison.Ordinal);
        var declaredApply = await f.Run("apply", declaration);
        declaredApply.ShouldNotLeakSecrets();
        declaredApply.ShouldNotHaveWrittenUnlessApplying();
        declaredApply.ExitCode.ShouldBe(0);
        f.Server.Registrations.ShouldBe(1);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_collection_that_is_missing_is_created_when_the_organization_exists()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var declaration = VaultwardenFixture.Declaration.Replace("collection: Shared", "collection: Second", StringComparison.Ordinal);
        var plan = await f.Run("plan", declaration);
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("PENDING collection 'Second': create", StringComparison.Ordinal);
        var apply = await f.Run("apply", declaration);
        apply.ShouldNotLeakSecrets();
        apply.ShouldNotHaveWrittenUnlessApplying();
        apply.ExitCode.ShouldBe(0, apply.Output);
        apply.Output.ShouldContain("CONVERGED collection 'Second' created", StringComparison.Ordinal);
        f.Server.CollectionNames.Count().ShouldBe(2);
    }

    [Fact]
    public async Task Two_collections_with_the_declared_name_are_refused()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.AddCollection(f.Server.CollectionNames.ToList().ShouldHaveSingleItem());
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("2 collections share the declared name", StringComparison.Ordinal);
    }
}
