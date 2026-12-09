namespace SharedKernel.Inventory.Tool;

/// <summary>The platforms, install routes and reach rules of a client catalog.</summary>
internal static class ClientVocabulary
{
    /// <summary>The platforms in the order the table reads them.</summary>
    internal static readonly string[] Platforms = ["android", "ios", "windows", "macos", "linux", "web", "ereader"];

    /// <summary>The platform names that a person reads.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["android"] = "Android",
        ["ios"] = "iOS",
        ["windows"] = "Windows",
        ["macos"] = "macOS",
        ["linux"] = "Linux",
        ["web"] = "Browser",
        ["ereader"] = "E-reader"
    };

    /// <summary>What each audience must be able to reach: a family service has to answer the phones and the desktops, an operator one only a browser.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Required = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["family"] = ["android", "ios", "windows", "macos", "web"],
        ["operator"] = ["web"]
    };

    /// <summary>The install routes of each platform. A Play-only app is a gap to declare, not a route.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Channels = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["android"] = ["fdroid", "fdroid-repo", "obtainium", "aurora", "browser-extension", "pwa"],
        ["ios"] = ["appstore", "os-builtin", "pwa"],
        ["windows"] = ["winget", "github-release", "browser", "browser-extension"],
        ["macos"] = ["brew", "github-release", "browser", "browser-extension"],
        ["linux"] = ["distro", "flatpak", "github-release", "browser", "browser-extension"],
        ["web"] = ["browser"],
        ["ereader"] = ["github-release", "vendor-cloud", "usb"]
    };
}
