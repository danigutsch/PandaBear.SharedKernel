namespace SharedKernel.Workstation;

/// <summary>The JSON shape of the keys that may log in.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Device">The device.</param>
/// <param name="AuthorizedKeys">The entries.</param>
internal sealed record InboundKeysDocument(int Version, string Device, IReadOnlyList<string> AuthorizedKeys);
