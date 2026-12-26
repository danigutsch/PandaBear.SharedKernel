namespace SharedKernel.Workstation;

/// <summary>The Hyper-V firewall rules of a Windows host.</summary>
internal interface IHyperVFirewall
{
    /// <summary>Reads the rules with the declared names from a policy store.</summary>
    /// <exception cref="InvalidOperationException">The rules cannot be read.</exception>
    Task<StoredHyperVRule[]> Read(string store, CancellationToken cancellationToken);

    /// <summary>Creates a declared rule, or gives the existing one its display name and addresses.</summary>
    /// <exception cref="InvalidOperationException">The rule cannot be written.</exception>
    Task Write(HyperVFirewallRule rule, IReadOnlyList<string> localAddresses, bool create, CancellationToken cancellationToken);
}
