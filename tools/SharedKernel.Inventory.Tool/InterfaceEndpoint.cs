namespace SharedKernel.Inventory.Tool;

/// <summary>One surface that a machine talks to. A credential is named, never carried.</summary>
/// <param name="Name">What the consumer calls the endpoint.</param>
/// <param name="Host">The portal-catalog host that the URL and the gate are read from.</param>
/// <param name="Path">The path appended to the base URL.</param>
/// <param name="Protocol">What a machine has to speak.</param>
/// <param name="Credential">How the consumer gets in, as declared field names and reference names in declared order, or <see langword="null"/> when none is needed.</param>
/// <param name="Note">One line a consumer needs and cannot derive, with white space collapsed.</param>
internal sealed record InterfaceEndpoint(string Name, string Host, string Path, string Protocol, IReadOnlyList<KeyValuePair<string, string>>? Credential, string? Note);
