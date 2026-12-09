namespace SharedKernel.Inventory.Tool;

/// <summary>What one server holds for the declared scope name.</summary>
/// <param name="Present">Whether a scope of that name exists.</param>
/// <param name="Enabled">Whether the server reports the scope as enabled.</param>
/// <param name="Scope">The scope detail, or <see langword="null"/> when absent.</param>
internal sealed record DhcpState(bool Present, bool Enabled, DhcpScope? Scope);
