namespace SharedKernel.Inventory.Tool;

/// <summary>Operator-selected site input, administrator reference and independent DNS listener.</summary>
/// <param name="Mode">The explicit operation.</param>
/// <param name="Path">The native declaration path.</param>
/// <param name="Origin">The administration API origin.</param>
/// <param name="User">The login username.</param>
/// <param name="PasswordEnvironment">The administrator password environment reference.</param>
/// <param name="Server">The authoritative DNS listener IP.</param>
/// <param name="Port">The authoritative listener TCP port.</param>
internal sealed record DnsRecordInvocation(string Mode, string Path, string? Origin, string? User, string? PasswordEnvironment, string? Server, int Port);
