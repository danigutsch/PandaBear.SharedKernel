namespace SharedKernel.InfrastructureInventory;

/// <summary>Declares the public, direct and independent standby paths of a Gatus and ntfy monitoring pair.</summary>
public sealed class MonitoringPair
{
    /// <summary>Gets the pair identifier selected by the operator.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the primary browser origin protected by the authorization redirect.</summary>
    public required Uri StatusIngress { get; init; }

    /// <summary>Gets the absolute authorization endpoint to which the primary browser origin redirects.</summary>
    public required Uri AuthorizationEndpoint { get; init; }

    /// <summary>Gets the primary Gatus origin reached independently of ingress.</summary>
    public required Uri DirectStatus { get; init; }

    /// <summary>Gets the primary ntfy ingress origin.</summary>
    public required Uri Notifications { get; init; }

    /// <summary>Gets the independently routed standby Gatus origin.</summary>
    public required Uri StandbyStatus { get; init; }

    /// <summary>Gets the independently routed standby ntfy origin.</summary>
    public required Uri StandbyNotifications { get; init; }

    /// <summary>Gets the managed ntfy topic whose anonymous publish policy is verified on each site.</summary>
    public required string Topic { get; init; }

    /// <summary>Gets the header names required on the standby ingress authorization error.</summary>
    public required IReadOnlyList<string> RequiredErrorHeaders { get; init; }

    /// <summary>Gets the header names that must be stripped from that response.</summary>
    public required IReadOnlyList<string> ForbiddenErrorHeaders { get; init; }
}
