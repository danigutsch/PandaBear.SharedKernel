namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Synthetic inventory data for validation tests.</summary>
internal static class InventoryFixture
{
    /// <summary>Creates a valid single-host inventory.</summary>
    public static Inventory ValidInventory() => new(
        [Host("example-1", "192.0.2.1")],
        [new InventoryNetwork("example-net")],
        [new InventoryRole("worker", ["cpu"])]);

    /// <summary>Creates a valid owner policy and attaches the supplied services.</summary>
    internal static Inventory WithServices(params InventoryService[] services) => ValidInventory() with
    {
        Services = services,
        RecipientGroups = [new("owner", false, [], ["age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h"])],
        Secrets = [new("account.sops.yaml", "owner")]
    };

    /// <summary>Creates a host on the synthetic network.</summary>
    public static InventoryHost Host(string id, string address) => new(
        id, ["worker"], [new InventoryAddress("example-net", address)], new Dictionary<string, string> { ["cpu"] = "example" });

    /// <summary>Creates a site with a managed host.</summary>
    internal static Inventory ManagedSite(HostManagement management)
    {
        var site = ValidInventory();
        return site with { Hosts = [site.Hosts[0] with { Management = management }] };
    }
}
