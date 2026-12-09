namespace SharedKernel.Inventory.Tool;

/// <summary>The <c>listeners</c> section: which ports of one host answer, which refuse, and what the host's own census may contain.</summary>
/// <param name="Address">The host that is connected to.</param>
/// <param name="Open">Ports that must accept a connection.</param>
/// <param name="Closed">Ports that must not accept one.</param>
/// <param name="Census">The host-side census, or <see langword="null"/> when none is declared.</param>
internal sealed record EndpointListenerSection(string Address, IReadOnlyList<int> Open, IReadOnlyList<int> Closed, EndpointCensus? Census);
