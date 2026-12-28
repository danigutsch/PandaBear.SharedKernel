namespace SharedKernel.Sandbox.Containers;

/// <summary>A connection that the proxy of a restore command refused.</summary>
/// <param name="Target">What the command asked for, such as <c>example.com:443</c>. It is text of the command: cut to a short length, and without control characters.</param>
/// <param name="Reason">Why it was refused.</param>
public sealed record SandboxDenial(string Target, string Reason);
