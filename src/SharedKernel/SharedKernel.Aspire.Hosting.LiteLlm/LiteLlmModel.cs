namespace Aspire.Hosting.ApplicationModel;

/// <summary>A model that the gateway offers.</summary>
/// <param name="Name">The name that clients use.</param>
/// <param name="Address">The base address of the server that has the model.</param>
/// <param name="ServerName">The name that this server uses for it.</param>
/// <param name="Key">The key of this server, or <see langword="null"/>.</param>
internal sealed record LiteLlmModel(string Name, ReferenceExpression Address, string ServerName, ParameterResource? Key);
