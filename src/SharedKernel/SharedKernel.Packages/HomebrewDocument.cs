namespace SharedKernel.Packages;

/// <summary>The <c>brew</c> section of <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Prefix">Optional. <c>native</c> (the default) for the prefix of the platform, or an absolute path.</param>
/// <param name="Casks">Optional. The entries of <c>packages.brew</c> that are casks; the others are formulae.</param>
/// <param name="Forbidden">Optional. The formulae and casks that must be neither declared nor installed.</param>
/// <param name="DisableAnalytics">Optional. Whether <c>apply</c> turns the Homebrew analytics off.</param>
/// <param name="AllowSudo">Optional. Whether Homebrew itself may start <c>sudo</c>, which some casks need.</param>
internal sealed record HomebrewDocument(
    string? Prefix = null,
    string[]? Casks = null,
    string[]? Forbidden = null,
    bool DisableAnalytics = false,
    bool AllowSudo = false);
