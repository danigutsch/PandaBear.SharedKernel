namespace SharedKernel.Inventory.Tool;

/// <summary>One difference between the sockets that a host listens on and what the declaration allows.</summary>
/// <param name="Kind"><c>undeclared</c>, <c>undeclared_v6</c>, <c>stale</c> or <c>unpinned</c>.</param>
/// <param name="Subject">The socket, port or range that the finding is about.</param>
/// <param name="Detail">Why it is a finding.</param>
internal sealed record ListenerFinding(string Kind, string Subject, string Detail);
