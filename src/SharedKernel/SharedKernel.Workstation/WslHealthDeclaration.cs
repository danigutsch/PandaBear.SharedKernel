namespace SharedKernel.Workstation;

/// <summary>The resources that a WSL distribution should have, and where a health check reports that it does not.</summary>
/// <param name="processors">Optional. The exact number of processors.</param>
/// <param name="minMemoryKiB">Optional. The least memory, as <c>MemTotal</c> of <c>/proc/meminfo</c>.</param>
/// <param name="maxMemoryKiB">Optional. The most memory.</param>
/// <param name="notifyAddress">Optional. The HTTPS address that gets the problems as text, without user information, query, or fragment.</param>
/// <param name="notifyUser">Optional. The user name for the address. The secret is then its password, and otherwise a bearer token.</param>
public sealed class WslHealthDeclaration(
    int? processors = null, long? minMemoryKiB = null, long? maxMemoryKiB = null, string? notifyAddress = null, string? notifyUser = null)
{
    private const int MaxUrlLength = 2048;

    /// <summary>Gets the exact number of processors, or <see langword="null"/>.</summary>
    public int? Processors { get; } = processors;

    /// <summary>Gets the least memory in KiB, or <see langword="null"/>.</summary>
    public long? MinMemoryKiB { get; } = minMemoryKiB;

    /// <summary>Gets the most memory in KiB, or <see langword="null"/>.</summary>
    public long? MaxMemoryKiB { get; } = maxMemoryKiB;

    /// <summary>Gets the HTTPS address that gets the problems, or <see langword="null"/>.</summary>
    public string? NotifyAddress { get; } = notifyAddress;

    /// <summary>Gets the user name for the address, or <see langword="null"/>.</summary>
    public string? NotifyUser { get; } = notifyUser;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Processors is <= 0 => "processors must be positive.",
        _ when MinMemoryKiB is <= 0 => "minMemoryKiB must be positive.",
        _ when MaxMemoryKiB is <= 0 || MaxMemoryKiB < MinMemoryKiB => "maxMemoryKiB must be positive and at least minMemoryKiB.",
        _ when NotifyAddress is not null && !IsPlainAddress(NotifyAddress) =>
            "notifyAddress must be an https address of at most 2048 characters without user information, query, fragment, and spaces.",
        _ when NotifyUser is not null && NotifyAddress is null => "notifyUser needs notifyAddress.",

        // WHY: Basic authentication ends the name at the first colon, so another part would become the password.
        _ when NotifyUser is not null && !DeclarationRules.IsName(NotifyUser, "._-@") => "notifyUser must have only ASCII letters, digits, ., _, -, and @, and not start with -.",
        _ => null,
    };

    private static bool IsPlainAddress(string value) =>
        value.Length <= MaxUrlLength
        && !value.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character) || character == '\\')
        && Uri.TryCreate(value, UriKind.Absolute, out var address)
        && address.Scheme == Uri.UriSchemeHttps
        && address is { UserInfo: "", Query: "", Fragment: "" }
        && !value.Contains('?', StringComparison.Ordinal)
        && !value.Contains('#', StringComparison.Ordinal);
}
