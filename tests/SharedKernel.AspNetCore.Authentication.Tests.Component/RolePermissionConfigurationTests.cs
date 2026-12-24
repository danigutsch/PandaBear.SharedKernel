using System.Net;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Verifies the role to permission maps that a host reads from its configuration.</summary>
[Trait(Testing.TestTraitNames.CategoryName, Testing.TestTraitValues.SecurityCategory)]
public sealed class RolePermissionConfigurationTests
{
    [Fact]
    public async Task A_configured_map_gives_a_role_one_permission_and_takes_another_away()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "admin": ["orders.read"], "reader": ["orders.write"] } } }""");
        await host.Start();

        // Act
        var write = await host.Request("reader", "orders.write");
        var read = await host.Request("reader", "orders.read");

        // Assert
        write.ShouldBe(HttpStatusCode.OK, "the configured map grants it");
        read.ShouldBe(HttpStatusCode.Forbidden, "only the default map grants it");
    }

    [Fact]
    public async Task A_configured_map_replaces_the_default_map_as_a_whole()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "owner": ["orders.read", "orders.write"] } } }""");
        await host.Start();

        // Act
        var owner = await host.Request("owner", "orders.write");
        var admin = await host.Request("admin", "orders.write");

        // Assert
        owner.ShouldBe(HttpStatusCode.OK);
        admin.ShouldBe(HttpStatusCode.Forbidden, "the configured map leaves the role out");
    }

    [Fact]
    public async Task Role_names_are_case_sensitive()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "Owner": ["orders.read", "orders.write"] } } }""");
        await host.Start();

        // Act
        var sameCase = await host.Request("Owner", "orders.read");
        var otherCase = await host.Request("owner", "orders.read");

        // Assert
        sameCase.ShouldBe(HttpStatusCode.OK);
        otherCase.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "Orders": { "RolePermissions": {} } }""")]
    public async Task The_defaults_apply_when_the_section_is_absent_or_an_empty_object(string configuration)
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(configuration);
        await host.Start();

        // Act
        var read = await host.Request("reader", "orders.read");
        var write = await host.Request("reader", "orders.write");

        // Assert
        read.ShouldBe(HttpStatusCode.OK);
        write.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_role_with_an_empty_list_holds_no_permission()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "admin": ["orders.read", "orders.write"], "reader": [] } } }""");
        await host.Start();

        // Act
        var read = await host.Request("reader", "orders.read");

        // Assert
        read.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("orders.raed")]
    [InlineData("Orders.Read")]
    public async Task Start_fails_and_names_the_role_that_grants_an_unknown_permission(string unknown)
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            $$"""{ "Orders": { "RolePermissions": { "admin": ["orders.read", "orders.write"], "reader": ["{{unknown}}"] } } }""");
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Failures.ShouldBe([$"Orders:RolePermissions:reader grants the unknown permission '{unknown}'."]);
    }

    [Fact]
    public async Task Start_fails_and_names_the_permission_that_no_role_holds()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "admin": ["orders.read"] } } }""");
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Failures.ShouldBe(["Orders:RolePermissions grants 'orders.write' to no role."]);
    }

    [Theory]
    [InlineData("orders.read")]
    [InlineData("orders.read,orders.write")]
    public async Task Start_fails_when_a_role_holds_one_text_instead_of_a_list(string text)
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            $$"""{ "Orders": { "RolePermissions": { "admin": ["orders.read", "orders.write"], "reader": "{{text}}" } } }""");
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Failures.ShouldBe(
            ["Orders:RolePermissions:reader holds one text instead of a list. Write each permission as an entry, such as Orders:RolePermissions:reader:0."]);
    }

    [Fact]
    public async Task Start_reports_every_problem_of_a_map_at_once()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrders(
            """{ "Orders": { "RolePermissions": { "admin": ["orders.raed", "orders.delete"], "reader": "orders.read" } } }""");
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Failures.ShouldBe(
        [
            "Orders:RolePermissions:reader holds one text instead of a list. Write each permission as an entry, such as Orders:RolePermissions:reader:0.",
            "Orders:RolePermissions:admin grants the unknown permission 'orders.raed'.",
            "Orders:RolePermissions:admin grants the unknown permission 'orders.delete'.",
            "Orders:RolePermissions grants 'orders.read' to no role.",
            "Orders:RolePermissions grants 'orders.write' to no role."
        ]);
    }

    [Fact]
    public async Task Two_maps_in_one_host_each_decide_for_their_own_scheme()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrdersAndCatalog(
            """
            {
              "Orders": { "RolePermissions": { "owner": ["orders.read", "orders.write"] } },
              "Catalog": { "RolePermissions": { "editor": ["catalog.write"] } }
            }
            """);
        await host.Start();

        // Act
        var ownerOrders = await host.Request("owner", "orders.write");
        var ownerCatalog = await host.Request("owner", "catalog.write");
        var editorOrders = await host.Request("editor", "orders.write");
        var editorCatalog = await host.Request("editor", "catalog.write");

        // Assert
        ownerOrders.ShouldBe(HttpStatusCode.OK);
        ownerCatalog.ShouldBe(HttpStatusCode.Forbidden);
        editorOrders.ShouldBe(HttpStatusCode.Forbidden);
        editorCatalog.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Orders", "Orders:RolePermissions:admin grants the unknown permission 'unknown'.")]
    [InlineData("Catalog", "Catalog:RolePermissions:admin grants the unknown permission 'unknown'.")]
    public async Task Start_fails_when_either_of_two_maps_is_wrong(string wrongMap, string expected)
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrdersAndCatalog(
            $$"""{ "{{wrongMap}}": { "RolePermissions": { "admin": ["orders.read", "orders.write", "catalog.write", "unknown"] } } }""");
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Failures.ShouldContain(expected);
    }

    [Fact]
    public async Task Start_reports_both_maps_when_both_are_wrong()
    {
        // Arrange
        await using var host = RolePermissionHost.WithOrdersAndCatalog(
            """
            {
              "Orders": { "RolePermissions": { "admin": ["orders.read"] } },
              "Catalog": { "RolePermissions": { "admin": [] } }
            }
            """);
        Func<Task> start = host.Start;

        // Act
        var failure = await start.ShouldThrow<AggregateException>();

        // Assert
        failure.InnerExceptions.Cast<OptionsValidationException>().SelectMany(static map => map.Failures).ShouldBe(
        [
            "Orders:RolePermissions grants 'orders.write' to no role.",
            "Catalog:RolePermissions grants 'catalog.write' to no role."
        ]);
    }
}
