namespace SharedKernel.Workstation;

/// <summary>One credential that Git keeps: an address, a user name, and the value of a decrypted document that is its password.</summary>
/// <param name="address">The address as <c>https://host</c>, also with a port.</param>
/// <param name="userName">The user name of the credential, which is not a secret.</param>
/// <param name="member">The password, as the names of the members that lead to it with <c>.</c> between them, such as <c>forge.token</c>.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class StoredCredential(string address, string userName, string member)
{
    /// <summary>Gets the address.</summary>
    public string Address { get; } = address ?? throw new ArgumentNullException(nameof(address));

    /// <summary>Gets the user name.</summary>
    public string UserName { get; } = userName ?? throw new ArgumentNullException(nameof(userName));

    /// <summary>Gets the path of the password in the document.</summary>
    public string Member { get; } = member ?? throw new ArgumentNullException(nameof(member));

    /// <summary>Gets why the credential is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !GitCredentialDeclaration.IsAddress(Address) => "address must be https:// and a lowercase host, with a port at most.",
        _ when !DeclarationRules.IsName(UserName, "._-@") => "userName must be letters, digits, ., _, -, and @, and not start with -.",
        _ when !Member.Split('.').All(static part => DeclarationRules.IsName(part, "_-")) => "member must be names of letters, digits, _, and - with . between them.",
        _ => null,
    };
}
