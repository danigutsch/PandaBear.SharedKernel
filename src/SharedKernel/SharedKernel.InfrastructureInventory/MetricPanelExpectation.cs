namespace SharedKernel.InfrastructureInventory;

/// <summary>Identifies one declared dashboard exception by its original target, with an operator-visible reason.</summary>
/// <param name="Board">The native dashboard filename.</param>
/// <param name="Title">The panel title.</param>
/// <param name="Expression">The provisioned expression before variable substitution.</param>
/// <param name="Reason">Why the site accepts an empty result from this panel.</param>
public sealed record MetricPanelExpectation(string Board, string Title, string Expression, string Reason);
