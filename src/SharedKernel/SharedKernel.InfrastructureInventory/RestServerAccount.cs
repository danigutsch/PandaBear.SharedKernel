namespace SharedKernel.InfrastructureInventory;

/// <summary>Names a restic REST client and its encrypted bcrypt password verifier.</summary>
/// <param name="Username">Private repository namespace and HTTP basic authentication username.</param>
/// <param name="Hash">Parameter and site-owned SOPS selector for a single bcrypt verifier.</param>
public sealed record RestServerAccount(string Username, ServicePassword Hash);
