namespace SharedKernel.Workstation;

/// <summary>
/// One credential helper that Git asks for one address. Two installed files hold it, so the global configuration only includes them: one
/// clears the helpers before it, and the other names the helper.
/// </summary>
/// <param name="address">The address as <c>https://host</c>, also with a port. The helper serves everything below it.</param>
/// <param name="helper">The installed file with the helper, below the home directory. A file of the kind <c>git-credential</c> installs it.</param>
/// <param name="reset">The installed file that clears earlier helpers of the address, below the home directory. Another declared file installs it.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class GitCredentialDeclaration(string address, string helper, string reset)
{
    /// <summary>Gets the address.</summary>
    public string Address { get; } = address ?? throw new ArgumentNullException(nameof(address));

    /// <summary>Gets the installed file with the helper.</summary>
    public string Helper { get; } = helper ?? throw new ArgumentNullException(nameof(helper));

    /// <summary>Gets the installed file that clears earlier helpers.</summary>
    public string Reset { get; } = reset ?? throw new ArgumentNullException(nameof(reset));

    /// <summary>Gets the only key that the two files set, as Git prints it.</summary>
    internal string Key => $"credential.{Address}.helper";

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsAddress(Address) => "address must be https:// and a lowercase host, with a port at most.",
        _ when !GitDeclaration.IsFile(Helper) => $"helper must be {GitDeclaration.FileRule}.",
        _ when !GitDeclaration.IsFile(Reset) || Reset == Helper => $"reset must be {GitDeclaration.FileRule}, and not that of helper.",
        _ => null,
    };

    /// <summary>Reports whether a text is <c>https://</c> and a lowercase host, with a port at most.</summary>
    internal static bool IsAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.GetLeftPart(UriPartial.Authority) == address && uri.UserInfo.Length == 0;
}
