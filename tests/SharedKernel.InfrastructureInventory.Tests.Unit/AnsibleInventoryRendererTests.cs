using SharedKernel.Results;
using static SharedKernel.InfrastructureInventory.Tests.Unit.InventoryFixture;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises the Ansible inventory projection with synthetic hosts.</summary>
public sealed class AnsibleInventoryRendererTests
{
    [Fact]
    public void Renders_deterministic_ansible_inventory_and_connections()
    {
        // Arrange
        var first = Host("example-1", "192.0.2.1");
        var second = Host("example-2", "192.0.2.2") with { RoleIds = ["worker", "backup", "worker"] };
        var roles = new InventoryRole[] { new("worker", []), new("backup", []) };
        var inventory = ValidInventory() with { Hosts = [second, first], Roles = roles };
        var reordered = inventory with { Hosts = [first, second], Roles = [.. roles.Reverse()] };
        const string expected = """
            {
              "all": {
                "hosts": {
                  "example-1": {
                    "ansible_host": "192.0.2.1"
                  },
                  "example-2": {
                    "ansible_host": "192.0.2.2"
                  }
                },
                "children": {
                  "backup": {
                    "hosts": {
                      "example-2": {}
                    }
                  },
                  "worker": {
                    "hosts": {
                      "example-1": {},
                      "example-2": {}
                    }
                  }
                }
              }
            }
            """ + "\n";

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory, "example-net");
        var reorderedResult = AnsibleInventoryRenderer.Render(reordered, "example-net");

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(expected.ReplaceLineEndings("\n"));
        reorderedResult.Value.ShouldBe(result.Value);
    }

    [Fact]
    public void Uses_host_alias_for_connections_when_no_network_is_selected()
    {
        // Arrange
        var inventory = ValidInventory();

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldContain("\"example-1\": {}", StringComparison.Ordinal);
        result.Value.ShouldNotContain("192.0.2.1", StringComparison.Ordinal);
        result.Value.ShouldNotContain("cpu", StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_ambiguous_connection_address()
    {
        // Arrange
        var inventory = ValidInventory();
        var host = inventory.Hosts[0] with
        {
            Addresses = [inventory.Hosts[0].Addresses[0], new InventoryAddress("example-net", "2001:db8::1")]
        };

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory with { Hosts = [host] }, "example-net");

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ToResult().ValidationErrors().Keys.ShouldBe(["hosts[0].addresses"]);
    }

    [Fact]
    public void Reports_an_invalid_model_before_rendering()
    {
        // Arrange
        var inventory = ValidInventory() with { Hosts = [Host("example-1", "invalid")] };

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory);

        // Assert
        result.ToResult().ValidationErrors().Keys.ShouldBe(["hosts[0].addresses[0].value"]);
    }

    [Fact]
    public void Reports_unknown_connection_network()
    {
        // Act
        var result = AnsibleInventoryRenderer.Render(ValidInventory(), "missing");

        // Assert
        result.ToResult().ValidationErrors().Keys.ShouldBe(["connectionNetwork"]);
    }

    [Theory]
    [InlineData("all")]
    [InlineData("ungrouped")]
    [InlineData("1hosts")]
    [InlineData("invalid group")]
    public void Rejects_reserved_or_invalid_ansible_group_names(string name)
    {
        // Arrange
        var inventory = ValidInventory() with { Roles = [new("worker", []), new(name, [])] };

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ToResult().ValidationErrors().Keys.ShouldBe(["roles[1].id"]);
    }

    [Fact]
    public void Rejects_host_ranges_that_ansible_would_expand()
    {
        // Arrange
        var inventory = ValidInventory() with { Hosts = [Host("example-[1:3]", "192.0.2.1")] };

        // Act
        var result = AnsibleInventoryRenderer.Render(inventory);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ToResult().ValidationErrors().Keys.ShouldBe(["hosts[0].id"]);
    }

    [Fact]
    public void Renders_declared_address_variables_from_separate_networks()
    {
        // Arrange
        var host = Host("first", "192.0.2.10") with
        {
            Addresses = [new("example-net", "192.0.2.10"), new("second-net", "198.51.100.10")]
        };
        var inventory = ValidInventory() with
        {
            Hosts = [host],
            Networks = [new("second-net"), new("example-net")],
            AnsibleAddressVariables = new Dictionary<string, string> { ["workload_address"] = "second-net", ["ansible_host"] = "example-net" }
        };

        // Act
        var rendered = AnsibleInventoryRenderer.Render(inventory).ShouldBeSuccess();

        // Assert
        rendered.ShouldContain("\"ansible_host\": \"192.0.2.10\"", StringComparison.Ordinal);
        rendered.ShouldContain("\"workload_address\": \"198.51.100.10\"", StringComparison.Ordinal);
        AnsibleInventoryRenderer.Render(inventory, "example-net").ShouldBeSuccess().ShouldBe(rendered);
        AnsibleInventoryRenderer.Render(inventory, "second-net").Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData("bad variable", "example-net")]
    [InlineData("1address", "example-net")]
    [InlineData("workload_address", "unknown")]
    public void Rejects_invalid_address_projections(string variable, string network)
    {
        // Act
        var inventory = ValidInventory() with
        {
            AnsibleAddressVariables = new Dictionary<string, string> { [variable] = network }
        };

        // Assert
        InventoryValidator.Validate(inventory).Status.ShouldBe(ResultStatus.Invalid);
        AnsibleInventoryRenderer.Render(inventory).Status.ShouldBe(ResultStatus.Invalid);
    }
}
