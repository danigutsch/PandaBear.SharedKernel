namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Checks how a host resolves its address on a network.</summary>
public sealed class InventoryHostTests
{
    [Fact]
    public void Has_the_address_declared_for_the_network()
    {
        var host = InventoryFixture.Host("example-1", "192.0.2.10") with
        {
            Addresses = [new("other-net", "198.51.100.10"), new("example-net", "192.0.2.10")]
        };

        host.AddressOn("example-net").ShouldBe("192.0.2.10");
    }

    [Theory]
    [InlineData("other-net")]
    [InlineData("EXAMPLE-NET")]
    public void Has_no_address_on_a_network_it_does_not_declare(string network)
    {
        var host = InventoryFixture.Host("example-1", "192.0.2.10");

        Action read = () => host.AddressOn(network);

        read.ShouldThrow<InvalidOperationException>();
    }
}
