namespace SharedKernel.Inventory.Tool;

/// <summary>One topic that a device must be able to read on one declared server.</summary>
/// <param name="Server">The declared server name, <c>primary</c> or <c>standby</c>.</param>
/// <param name="Topic">The topic name.</param>
internal sealed record NtfyTopicRead(string Server, string Topic);
