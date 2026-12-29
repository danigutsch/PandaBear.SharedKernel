namespace SharedKernel.Workstation;

/// <summary>That Windows prefers the IPv4 address of <c>localhost</c>.</summary>
/// <param name="preferIpv4">Whether 127.0.0.1 comes before ::1, which must be <see langword="true"/>. Without the declaration Windows keeps its order.</param>
public sealed class LoopbackOrderDeclaration(bool preferIpv4)
{
    /// <summary>Gets whether 127.0.0.1 comes before ::1.</summary>
    public bool PreferIpv4 { get; } = preferIpv4;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => PreferIpv4 ? null : "preferIpv4 must be true. Remove the section to leave the order as it is.";
}
