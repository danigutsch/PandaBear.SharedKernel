using SharedKernel.Results;
using static SharedKernel.InfrastructureInventory.Tests.Unit.InventoryFixture;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises the provider-neutral inventory against synthetic input.</summary>
public sealed class InventoryValidatorTests
{
    [Fact]
    public void Accepts_inventory_with_known_references_and_required_hardware_facts()
    {
        // Arrange
        var inventory = ValidInventory();

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("2001:db8::1", "2001:0db8:0:0:0:0:0:1")]
    [InlineData("192.0.2.1", "::ffff:192.0.2.1")]
    public void Reports_duplicate_address_within_the_same_network_using_canonical_address_equality(string first, string second)
    {
        // Arrange
        var inventory = ValidInventory() with
        {
            Hosts =
            [
                Host("example-1", first),
                Host("example-2", second)
            ]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors().Keys.ShouldBe(["hosts[1].addresses[0].value"]);
    }

    [Fact]
    public void Allows_equal_addresses_on_distinct_networks()
    {
        // Arrange
        var inventory = ValidInventory() with
        {
            Networks = [new InventoryNetwork("example-net"), new InventoryNetwork("isolated-net")],
            Hosts =
            [
                Host("example-1", "192.0.2.1"),
                Host("example-2", "192.0.2.1") with { Addresses = [new InventoryAddress("isolated-net", "192.0.2.1")] }
            ]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Combines_unknown_role_dangling_network_and_missing_hardware_errors()
    {
        // Arrange
        var inventory = ValidInventory() with
        {
            Hosts =
            [
                Host("example-1", "192.0.2.1") with
                {
                    RoleIds = ["unknown", "worker"],
                    Addresses = [new InventoryAddress("missing", "192.0.2.1")],
                    HardwareFacts = new Dictionary<string, string> { ["cpu"] = " " }
                }
            ]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        var errors = result.ValidationErrors();
        errors.Keys.ShouldBe(["hosts[0].roles[0]", "hosts[0].hardwareFacts", "hosts[0].addresses[0].network"]);
        errors["hosts[0].hardwareFacts"].ShouldBe(["A hardware fact required by roles[0].requiredHardwareFacts[0] is missing."]);
    }

    [Fact]
    public void Reports_duplicate_identifiers_in_each_collection()
    {
        // Arrange
        var inventory = ValidInventory() with
        {
            Networks = [new InventoryNetwork("example-net"), new InventoryNetwork("example-net")],
            Roles = [new InventoryRole("worker", []), new InventoryRole("worker", [])],
            Hosts = [Host("example-1", "192.0.2.1"), Host("example-1", "192.0.2.2")]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors().Keys.ShouldBe(["networks[1].id", "roles[1].id", "hosts[1].id"]);
    }

    [Fact]
    public void Reports_empty_identifiers_and_required_fact_names()
    {
        // Arrange
        var inventory = ValidInventory() with
        {
            Hosts = [Host(" ", "192.0.2.1")],
            Roles = [new InventoryRole("worker", [" "])]
        };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].id", "roles[0].requiredHardwareFacts[0]"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("example.invalid")]
    [InlineData("127.1")]
    [InlineData("0300.0.2.1")]
    [InlineData("3221225985")]
    [InlineData("0xc0000201")]
    [InlineData("[2001:db8::1]:2200")]
    [InlineData("[2001:db8::1]")]
    [InlineData("fe80::1%1")]
    public void Reports_invalid_or_scoped_ip_addresses(string value)
    {
        // Arrange
        var inventory = ValidInventory() with { Hosts = [Host("example-1", value)] };

        // Act
        var result = InventoryValidator.Validate(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ValidationErrors().Keys.ShouldBe(["hosts[0].addresses[0].value"]);
    }
}
