namespace SharedKernel.Inventory.Tool;

/// <summary>One device that is its own ntfy user and the topics it must read.</summary>
/// <param name="Name">The ntfy user name of the device.</param>
/// <param name="PasswordReference">The name of the environment variable that holds the device password; the declaration never holds it.</param>
/// <param name="Reads">The topics the device must read, each on one server.</param>
internal sealed record NtfyDevice(string Name, string PasswordReference, IReadOnlyList<NtfyTopicRead> Reads);
