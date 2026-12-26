namespace SharedKernel.Sandbox;

/// <summary>
/// Decides which Git settings need an accepted risk. Many keys make Git run a program or read another file, and new ones appear, so only
/// known harmless keys pass.
/// </summary>
internal static class GitConfigurationPolicy
{
    private static readonly HashSet<string> Harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        "user.name", "user.email", "user.signingKey", "author.name", "author.email", "committer.name", "committer.email",
        "gpg.format", "commit.gpgSign", "tag.gpgSign",
    };

    /// <summary>Returns the risk of the keys that are not known to be harmless, or nothing.</summary>
    public static IEnumerable<(string Flag, bool Accepted, string Message)> Risks(SettingsConfiguration settings, SettingsRiskFlags flags)
    {
        var keys = (settings.GitConfiguration ?? new Dictionary<string, string>()).Keys.Where(static key => !Harmless.Contains(key)).ToArray();
        return keys.Length == 0
            ? []
            : [("--accept-risk-git-configuration", flags.GitConfiguration, $"$.settings.gitConfiguration sets {string.Join(", ", keys)}, which can make Git run a program or read another file, also outside the sandbox.")];
    }
}
