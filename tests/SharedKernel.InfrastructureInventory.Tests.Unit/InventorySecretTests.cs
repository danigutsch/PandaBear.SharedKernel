using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises declared SOPS access without opening encrypted files.</summary>
public sealed class InventorySecretTests
{
    private const string Admin = "age1s6ljywnmxkxndew9qztcjgfa3lsqfwe0rec66a9jjugzuxaagg3sgumkyf";
    private const string Owner = "age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h";

    [Fact]
    public void Shared_access_requires_two_distinct_admins_even_when_an_owner_is_present()
    {
        // Arrange
        var inventory = InventoryFixture.ValidInventory() with
        {
            RecipientGroups = [new("example", true, [Admin], [Owner])],
            Secrets = [new("example.sops.yaml", "example")]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["recipientGroups[0].admins"]);
    }

    [Fact]
    public void Multiple_owners_require_shared_custody()
    {
        // Arrange
        var inventory = InventoryFixture.ValidInventory() with { RecipientGroups = [new("example", false, [], [Admin, Owner])] };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.ValidationErrors().Keys.ShouldContain("recipientGroups[0].admins");
    }

    [Fact]
    public void Refuses_unknown_group_and_invalid_file_reference()
    {
        // Arrange
        var inventory = InventoryFixture.ValidInventory() with { Secrets = [new("../outside.sops.yaml", "missing")] };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.ValidationErrors().Keys.ShouldContain("secrets[0].path");
        result.ValidationErrors().Keys.ShouldContain("secrets[0].recipientGroup");
    }

    [Fact]
    public void Normalizes_recipients_before_counting_admins_and_checks_private_input()
    {
        // Arrange
        var group = new InventoryRecipientGroup("example", true, [Admin, Admin.ToUpperInvariant()], ["invalid-private-input"]);

        // Act
        var result = group.ExpectedRecipients();

        // Assert
        var errors = result.ToResult().ValidationErrors();
        errors["recipientGroup.admins"].Length.ShouldBe(2);
        errors["recipientGroup.owners"].ShouldHaveSingleItem().ShouldNotContain("invalid-private-input", StringComparison.Ordinal);
    }

    [Fact]
    public void Allows_one_owner_and_shared_admin_owner_membership()
    {
        // Arrange
        var group = new InventoryRecipientGroup("example", false, [Admin], [Admin]);

        // Act
        var result = group.ExpectedRecipients();

        // Assert
        result.Value.Count.ShouldBe(1);
    }

    [Fact]
    public void Rejects_unsupported_and_duplicate_portable_paths()
    {
        // Arrange
        var inventory = InventoryFixture.ValidInventory() with
        {
            RecipientGroups = [new("example", false, [], [Owner])],
            Secrets = [new("A.sops.yaml", "example"), new("a.sops.yaml", "example"), new("sample.sops.txt", "example")]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["secrets[1].path", "secrets[2].path"]);
    }
}
