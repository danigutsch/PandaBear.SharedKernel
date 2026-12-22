namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves what apply does and does not do to items it did not create: nothing undeclared is touched, a person's additions survive an update, a type change moves the old item to the trash, and a seed-only value is never overwritten.</summary>
public sealed class VaultwardenMergeTests
{
    [Fact]
    public async Task An_undeclared_item_is_reported_and_left_untouched_and_nothing_is_ever_deleted()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var stranger = f.Seed("someone else's login", 1);
        var before = stranger.ToJsonString();
        f.Stored["app.sops.yaml#vault.beta"] = "beta-rotated-value";
        f.Server.Writes.Clear();
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("NOTE undeclared item 'someone else's login' is in the collection and left alone", StringComparison.Ordinal);
        f.Server.Ciphers.First(item => item["id"]!.GetValue<string>() == stranger["id"]!.GetValue<string>()).ToJsonString().ShouldBe(before);
        f.Server.Writes.ShouldNotContain(static line => line.StartsWith("DELETE", StringComparison.Ordinal) || line.Contains("delete", StringComparison.Ordinal));
        f.Server.Ciphers.Count.ShouldBe(3);
    }

    [Fact]
    public async Task An_update_keeps_what_a_person_added_to_the_item()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Remove(static item => item["type"]!.GetValue<int>() == 1);
        var person = f.Seed("beta login", 1, "old-value", extras: true);
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("update value, username, address", StringComparison.Ordinal);
        using var key = f.OrganizationKey();
        var login = f.Server.Ciphers.Where(item => item["id"]!.GetValue<string>() == person["id"]!.GetValue<string>()).ToList().ShouldHaveSingleItem();
        VaultwardenFixture.Text(login["login"]!["password"], key).ShouldBe(VaultwardenFixture.BetaValue);
        VaultwardenFixture.Text(login["login"]!["totp"], key).ShouldBe("totp-seed-value");
        VaultwardenFixture.Text(login["fields"]![0]!["value"], key).ShouldBe("recovery-code-value");
        var addresses = login["login"]!["uris"]!.AsArray().Select(uri => VaultwardenFixture.Text(uri!["uri"], key)).ToList();
        addresses.ShouldContain("https://person.example.test");
        addresses.ShouldContain("https://beta.example.test");
        addresses.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_note_update_keeps_other_custom_fields_and_replaces_only_the_declared_one()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Remove(static item => item["type"]!.GetValue<int>() == 2);
        f.Seed("alpha token", 2, extras: true);
        var reapplied = await f.Run("apply");
        reapplied.ShouldNotLeakSecrets();
        reapplied.ShouldNotHaveWrittenUnlessApplying();
        reapplied.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        var note = f.Server.Ciphers.Where(item => item["type"]!.GetValue<int>() == 2).ToList().ShouldHaveSingleItem();
        var names = note["fields"]!.AsArray().Select(field => VaultwardenFixture.Text(field!["name"], key)).ToList();
        names.ShouldBe(["recovery", "token"]);
        VaultwardenFixture.Text(note["fields"]![1]!["value"], key).ShouldBe(VaultwardenFixture.AlphaValue);
    }

    [Fact]
    public async Task A_type_change_moves_the_old_item_to_the_trash_and_creates_the_new_one()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Server.Remove(static item => item["type"]!.GetValue<int>() == 1);
        var old = f.Seed("beta login", 2);
        var plan = await f.Run("plan");
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("replace, because its type differs; the old item moves to the trash", StringComparison.Ordinal);
        f.Server.Writes.Clear();
        var reapplied = await f.Run("apply");
        reapplied.ShouldNotLeakSecrets();
        reapplied.ShouldNotHaveWrittenUnlessApplying();
        reapplied.ExitCode.ShouldBe(0);
        f.Server.Writes.Count.ShouldBe(2);
        f.Server.Writes.ShouldContain(static line => line.Contains("delete-admin", StringComparison.Ordinal));
        old["deletedDate"].ShouldNotBeNull();
        f.Server.Ciphers.Count(static item => item["deletedDate"] is null).ShouldBe(2);
        f.Server.Ciphers.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_seed_only_value_is_written_when_the_item_is_missing_and_never_overwritten_afterwards()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var declaration = VaultwardenFixture.Declaration.Replace("username: svc,", "username: svc, seedOnly: true,", StringComparison.Ordinal);

        // Assert
        var applied = await f.Run("apply", declaration);
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        var login = f.Server.Ciphers.Where(item => item["type"]!.GetValue<int>() == 1).ToList().ShouldHaveSingleItem();
        VaultwardenFixture.Text(login["login"]!["password"], key).ShouldBe(VaultwardenFixture.BetaValue);
        f.Stored["app.sops.yaml#vault.beta"] = "a-person-rotated-this-elsewhere";
        f.Server.Writes.Clear();
        var again = await f.Run("apply", declaration);
        again.ShouldNotLeakSecrets();
        again.ShouldNotHaveWrittenUnlessApplying();
        again.ExitCode.ShouldBe(0, again.Output);
        f.Server.Writes.ShouldBeEmpty();
        VaultwardenFixture.Text(login["login"]!["password"], key).ShouldBe(VaultwardenFixture.BetaValue);
    }

    [Fact]
    public async Task Two_items_with_the_declared_name_are_refused_because_none_can_be_chosen()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Seed("beta login", 1);
        f.Server.Writes.Clear();
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("2 items in the collection are named 'beta login'", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_item_in_the_trash_or_another_collection_is_not_the_declared_item()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var other = f.Seed("beta login", 1);
        other["collectionIds"] = new System.Text.Json.Nodes.JsonArray(Guid.NewGuid().ToString());
        var trashed = f.Seed("beta login", 1);
        trashed["deletedDate"] = "2030-01-01T00:00:00Z";
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_item_the_organization_key_cannot_open_is_ignored_rather_than_reported()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        var foreign = f.Seed("foreign", 1);
        foreign["name"] = "2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
        var result = await f.Run("verify");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("foreign", StringComparison.Ordinal);
    }
}
