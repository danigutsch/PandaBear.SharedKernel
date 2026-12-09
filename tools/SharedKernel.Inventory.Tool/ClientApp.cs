namespace SharedKernel.Inventory.Tool;

/// <summary>One app that opens a service.</summary>
/// <param name="Name">The name in the app's own store listing.</param>
/// <param name="Role"><c>primary</c> or <c>alternate</c>.</param>
/// <param name="Upstream">The project or store page that a person can verify, as an absolute web address.</param>
/// <param name="Installs">The install route per platform.</param>
internal sealed record ClientApp(string Name, string Role, string Upstream, IReadOnlyDictionary<string, ClientInstall> Installs);
