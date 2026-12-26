namespace SharedKernel.Sandbox;

/// <summary>The optional <c>settings</c> section of <c>.config/sharedkernel-sandbox.json</c>: what <c>dotnet sandbox settings</c> manages in an agent settings file.</summary>
/// <param name="Profile">Name of a built-in profile; only <c>dotnet</c> exists. Without it nothing but the lists below is managed.</param>
/// <param name="Target">Settings file relative to the root; defaults to the agent format's own file, <c>.claude/settings.json</c> for Claude Code.</param>
/// <param name="AllowWrite">Entries for <c>sandbox.filesystem.allowWrite</c>.</param>
/// <param name="DenyWrite">Entries for <c>sandbox.filesystem.denyWrite</c>.</param>
/// <param name="DenyRead">Entries for <c>sandbox.filesystem.denyRead</c>. The top-level <c>deniedReadPaths</c> are always added too.</param>
/// <param name="AllowedDomains">Entries for <c>sandbox.network.allowedDomains</c>.</param>
/// <param name="ExcludedCommands">Entries for <c>sandbox.excludedCommands</c>; widens what runs unsandboxed, so it needs a risk flag.</param>
/// <param name="RemoveDenyRead">Entries removed from <c>sandbox.filesystem.denyRead</c>; needs a risk flag.</param>
/// <param name="AllowAllUnixSockets">Sets <c>sandbox.network.allowAllUnixSockets</c> to true when true; needs a risk flag.</param>
/// <param name="WriteNuGetFolders">Profile <c>dotnet</c>: allow writing the NuGet package folders.</param>
/// <param name="WriteDotnetHome">Profile <c>dotnet</c>: allow writing <c>~/.dotnet</c>.</param>
/// <param name="AllowSdkDownload">Profile <c>dotnet</c>: allow the domain that hosts SDK downloads.</param>
/// <param name="Environment">Profile <c>dotnet</c>: set the environment variables that keep build servers from outliving a command. Defaults to true.</param>
public sealed record SettingsConfiguration(
    string? Profile = null,
    string? Target = null,
    IReadOnlyList<string>? AllowWrite = null,
    IReadOnlyList<string>? DenyWrite = null,
    IReadOnlyList<string>? DenyRead = null,
    IReadOnlyList<string>? AllowedDomains = null,
    IReadOnlyList<string>? ExcludedCommands = null,
    IReadOnlyList<string>? RemoveDenyRead = null,
    bool AllowAllUnixSockets = false,
    bool WriteNuGetFolders = false,
    bool WriteDotnetHome = false,
    bool AllowSdkDownload = false,
    bool Environment = true)
{
    /// <summary>Gets whether <c>sandbox.enabled</c> is set to true, so that commands run in the sandbox.</summary>
    public bool EnableSandbox { get; init; }

    /// <summary>Gets whether <c>sandbox.autoAllowBashIfSandboxed</c> is set to true, so that a sandboxed command needs no approval.</summary>
    public bool AutoAllowSandboxedCommands { get; init; }

    /// <summary>
    /// Gets whether entries of <c>allowedDomains</c> and <c>excludedCommands</c> that the configuration lacks are removed, and
    /// <c>allowAllUnixSockets</c> is set back to false unless the configuration asks for it.
    /// </summary>
    public bool RemoveUndeclaredAccess { get; init; }

    /// <summary>Gets whether every <c>denyRead</c> path is also denied to the file tool of the agent, with entries in <c>permissions.deny</c>.</summary>
    public bool DenyReadTool { get; init; }

    /// <summary>Gets the folder whose repositories, up to two levels below it, get their <c>.git/hooks</c> and <c>.git/config</c> added to <c>denyWrite</c>.</summary>
    public string? ProtectRepositoriesBelow { get; init; }

    /// <summary>Gets the Git settings that the commands of the agent see, such as <c>gpg.format</c>, through <c>GIT_CONFIG_COUNT</c> and its variables.</summary>
    public IReadOnlyDictionary<string, string>? GitConfiguration { get; init; }
}
