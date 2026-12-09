namespace SharedKernel.InfrastructureInventory;

/// <summary>Initial local document administrator, retained independently of federated access.</summary>
/// <param name="Username">Local login name.</param>
/// <param name="Email">Contact address for this operator.</param>
/// <param name="Password">Encrypted initial password reference.</param>
public sealed record PaperlessOwner(string Username, string Email, ServicePassword Password);
