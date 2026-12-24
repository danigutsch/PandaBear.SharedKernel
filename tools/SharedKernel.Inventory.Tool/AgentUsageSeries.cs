namespace SharedKernel.Inventory.Tool;

/// <summary>What the usage of one harness is counted by.</summary>
/// <param name="Harness">The harness, which becomes the service name.</param>
/// <param name="Provider">The model provider.</param>
/// <param name="Model">The requested model.</param>
/// <param name="Agent">The agent, or <see langword="null"/> when the harness names none.</param>
internal readonly record struct AgentUsageSeries(string Harness, string Provider, string Model, string? Agent);
