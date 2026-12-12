namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Supplies a synthetic variable document and its inventory.</summary>
internal static class VariableSite
{
    /// <summary>A group variable file.</summary>
    internal const string File = "group_vars/all/service.yml";

    /// <summary>Builds a site with one address and one declared role.</summary>
    internal static Inventory WithTemplate(string template, string name = File) => new(
        [new InventoryHost("lab", ["worker"], [new InventoryAddress("lan", "192.0.2.2")], new Dictionary<string, string>())],
        [new InventoryNetwork("lan")],
        [new InventoryRole("worker", [])])
    {
        VariableDocuments = new Dictionary<string, string> { [name] = template }
    };
}
