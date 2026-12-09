namespace SharedKernel.Inventory.Tool;

/// <summary>One authenticator device of a person, as the report shows it. The secret of the device is never read.</summary>
/// <param name="Endpoint">The path segment of the device class under <c>authenticators/admin</c>.</param>
/// <param name="Pk">The key of the device.</param>
/// <param name="Name">The name the person gave it.</param>
/// <param name="Type">The human-readable class.</param>
/// <param name="Created">When it was created.</param>
internal sealed record AuthentikDevice(string Endpoint, string Pk, string Name, string Type, string Created);
