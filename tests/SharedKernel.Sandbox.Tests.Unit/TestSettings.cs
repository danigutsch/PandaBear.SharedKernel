namespace SharedKernel.Sandbox.Tests.Unit;

/// <summary>Builds desired settings with only the entries a test names.</summary>
internal static class TestSettings
{
    /// <summary>Returns desired settings with the given entries and every other list empty.</summary>
    public static DesiredSettings Desired(
        string[]? allowWrite = null,
        string[]? denyRead = null,
        string[]? domains = null,
        string[]? excluded = null,
        string[]? removeDenyRead = null,
        bool sockets = false,
        Dictionary<string, string>? environment = null) =>
        new(null, allowWrite ?? [], [], denyRead ?? [], domains ?? [], excluded ?? [], removeDenyRead ?? [], sockets, environment ?? [], []);

    /// <summary>Returns what the settings ask for in a home folder, with <c>~/.ssh</c> as the one denied path of the configuration.</summary>
    public static DesiredSettings Build(string home, SettingsConfiguration settings) =>
        DesiredSettings.Build(new SandboxConfiguration(1, ["~/.ssh"], settings), new SettingsRiskFlags(false, false, false), [home], enforce: true);

    /// <summary>Returns the Git settings that sign with an ssh key.</summary>
    public static Dictionary<string, string> Signing(string key) => new() { ["gpg.format"] = "ssh", ["user.signingkey"] = key };

    /// <summary>Returns a configuration with one Git setting.</summary>
    public static SandboxConfiguration WithGit(string key, string value) =>
        new(1, ["~/.ssh"], new SettingsConfiguration { GitConfiguration = new Dictionary<string, string> { [key] = value } });
}
