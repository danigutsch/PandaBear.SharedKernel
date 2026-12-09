using System.Net;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared host-side census of listening sockets and the rules it is judged by.</summary>
/// <param name="File">The repository-relative file that holds the output of <c>ss -H -ltn</c> or <c>netstat -an -p tcp</c>.</param>
/// <param name="Format">The census format: <c>ss</c> or <c>netstat</c>.</param>
/// <param name="Reach">Whether each socket's port is also connected to from where the tool runs.</param>
/// <param name="EdgeAttested">The date a person last measured the edge firewall from outside, or <see langword="null"/> when it never was.</param>
/// <param name="Tailnet">The address ranges that are reachable, but not from the segment.</param>
/// <param name="Policy">What may listen.</param>
internal sealed record EndpointCensus(string File, string Format, bool Reach, DateOnly? EdgeAttested, IReadOnlyList<IPNetwork> Tailnet, ListenerPolicy Policy);
