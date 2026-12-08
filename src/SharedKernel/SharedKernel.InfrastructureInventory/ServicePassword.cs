namespace SharedKernel.InfrastructureInventory;

/// <summary>Names a secret Aspire parameter and its site-owned SOPS selector.</summary>
/// <param name="Parameter">The Aspire parameter name.</param>
/// <param name="Secret">The encrypted file and field selected by the operator.</param>
public sealed record ServicePassword(string Parameter, string Secret)
{
    /// <summary>Gets the variable the Compose publisher uses for this parameter.</summary>
    public string ComposeVariable => Parameter.Replace('-', '_').ToUpperInvariant();
}
