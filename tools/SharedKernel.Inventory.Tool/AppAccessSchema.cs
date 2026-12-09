namespace SharedKernel.Inventory.Tool;

/// <summary>How an observed app's values spell the settings that publish a port, which belongs to the app's schema and not to this tool.</summary>
/// <param name="Addresses">The name of the list of addresses that a port publishes on.</param>
/// <param name="Mode">The name of the sibling setting that says whether the port is exposed.</param>
/// <param name="Exposed">The value of that setting that means the port is published by design.</param>
/// <param name="HostNetwork">The name of the setting that is true when the app binds the host's interfaces directly.</param>
/// <param name="Path">The name of the setting that holds a host path the app binds.</param>
internal sealed record AppAccessSchema(string Addresses, string Mode, string Exposed, string HostNetwork, string Path);
