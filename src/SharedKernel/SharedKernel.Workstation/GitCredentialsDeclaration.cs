using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// Which values of a decrypted document Git keeps as credentials, through the credential helper that the account has for each address. It
/// names neither the document nor the helper.
/// </summary>
/// <param name="receipt">
/// The file below the home directory that records the last delivery. It names the revision of the document, and has nothing that depends
/// on a value.
/// </param>
/// <param name="credentials">The credentials. An address has each user name once.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class GitCredentialsDeclaration(string receipt, IReadOnlyList<StoredCredential> credentials)
{
    /// <summary>Gets the file that records the last delivery.</summary>
    public string Receipt { get; } = receipt ?? throw new ArgumentNullException(nameof(receipt));

    /// <summary>Gets the credentials.</summary>
    public IReadOnlyList<StoredCredential> Credentials { get; } = credentials ?? throw new ArgumentNullException(nameof(credentials));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        (DeclarationRules.IsRelativePath(Receipt) && !Receipt.Contains('\\', StringComparison.Ordinal) ? null : "receipt must be a path below the home directory with / separators and without empty, . or .. segments.")
        ?? (Credentials.Count == 0 ? "credentials must have at least one credential." : null)
        ?? Credentials
            .Select(static (credential, index) => (credential is null ? "address is missing." : credential.Problem) is { } problem ? string.Create(CultureInfo.InvariantCulture, $"credentials[{index}].{problem}") : null)
            .FirstOrDefault(static problem => problem is not null)
        ?? Credentials
            .GroupBy(static credential => (credential.Address, credential.UserName))
            .Where(static group => group.Count() > 1)
            .Select(static group => $"credentials names {group.Key.UserName} of {group.Key.Address} more than once.")
            .FirstOrDefault();
}
