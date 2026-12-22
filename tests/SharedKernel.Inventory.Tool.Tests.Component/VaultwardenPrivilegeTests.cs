using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an account with more or less organization privilege than sync needs is refused before any change, and that the declaration decides when ownership is needed.</summary>
public sealed class VaultwardenPrivilegeTests
{
    private const string Remedy = "use a manager with access to all collections, then run again\n";

    [Theory]
    [InlineData("plan", 1)]
    [InlineData("apply", 1)]
    [InlineData("verify", 1)]
    public async Task An_owner_is_refused_when_the_declaration_does_not_create_the_organization(string verb, int exit)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Writes.Clear();
        var closed = VaultwardenSites.With("create: true", "create: false");
        await f.Expect(verb, closed, exit, "FAILED the sync account is an owner of organization 'Home', which is more than sync needs; " + Remedy);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, true, "an administrator of organization 'Home', which is more than sync needs; ")]
    [InlineData(1, false, "an administrator of organization 'Home', which is more than sync needs; ")]
    [InlineData(2, true, "an ordinary user of organization 'Home', which cannot read or write the organization's items; ")]
    [InlineData(2, false, "an ordinary user of organization 'Home', which cannot read or write the organization's items; ")]
    public async Task An_administrator_and_an_ordinary_user_are_refused_whatever_the_declaration_creates(int role, bool create, string described)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Writes.Clear();
        f.Server.OrganizationRole = role;
        var declaration = create ? VaultwardenFixture.Declaration : VaultwardenSites.With("create: true", "create: false");
        await f.Expect("apply", declaration, 1, "FAILED the sync account is " + described + Remedy);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(3, "absent")]
    [InlineData(3, "false")]
    [InlineData(3, "text")]
    [InlineData(3, "number")]
    [InlineData(4, "absent")]
    [InlineData(4, "false")]
    [InlineData(4, "text")]
    [InlineData(4, "number")]
    public async Task A_manager_without_the_right_to_edit_any_collection_is_refused(int role, string permission)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Writes.Clear();
        f.Server.OrganizationRole = role;
        f.Server.EditAnyCollection = permission switch
        {
            "false" => JsonValue.Create(false),
            "text" => JsonValue.Create("true"),
            "number" => JsonValue.Create(1),
            _ => null,
        };
        await f.Expect("apply", VaultwardenSites.With("create: true", "create: false"), 1, "FAILED the sync account is not allowed to edit any collection of organization 'Home'; " + Remedy);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task A_manager_with_the_right_to_edit_any_collection_is_accepted(int role)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Server.OrganizationRole = role;
        var result = await f.Run("verify", VaultwardenSites.With("create: true", "create: false"));
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task An_owner_is_accepted_where_the_organization_is_created()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(0, result.Output);
    }
}
