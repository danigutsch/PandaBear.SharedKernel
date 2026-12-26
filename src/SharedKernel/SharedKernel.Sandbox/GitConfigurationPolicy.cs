namespace SharedKernel.Sandbox;

/// <summary>
/// Decides which Git settings need an accepted risk. Many keys make Git run a program or read another file, and new ones appear, so only
/// known harmless keys pass. Signing can be turned on without an accepted risk, but not off.
/// </summary>
internal static class GitConfigurationPolicy
{
    private static readonly HashSet<string> Harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        "user.name", "user.email", "user.signingKey", "author.name", "author.email", "committer.name", "committer.email",
        "gpg.format",
    };

    private static readonly HashSet<string> Signing = new(StringComparer.OrdinalIgnoreCase) { "commit.gpgSign", "tag.gpgSign" };

    /// <summary>The values that Git reads as true.</summary>
    private static readonly HashSet<string> On = new(StringComparer.OrdinalIgnoreCase) { "true", "yes", "on", "1" };

    /// <summary>Returns the risk of the settings that are not known to be harmless, or nothing.</summary>
    public static IEnumerable<(string Flag, bool Accepted, string Message)> Risks(SettingsConfiguration settings, SettingsRiskFlags flags)
    {
        var keys = (settings.GitConfiguration ?? new Dictionary<string, string>())
            .Where(static entry => !Harmless.Contains(entry.Key) && !(Signing.Contains(entry.Key) && On.Contains(entry.Value)))
            .Select(static entry => entry.Key)
            .ToArray();
        return keys.Length == 0
            ? []
            : [("--accept-risk-git-configuration", flags.GitConfiguration, $"$.settings.gitConfiguration sets {string.Join(", ", keys)}, which can make Git run a program, read another file, or stop signing, also outside the sandbox.")];
    }
}
