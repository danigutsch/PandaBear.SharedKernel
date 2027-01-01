using System.Security.Cryptography;

namespace SharedKernel.Workstation;

/// <summary>A credential that the keyring has. The password is cleared by <see cref="Dispose"/>.</summary>
/// <param name="userName">The user name.</param>
/// <param name="password">The password, as the bytes that the keyring keeps.</param>
public sealed class GitKeyringItem(string userName, byte[] password) : IDisposable
{
    /// <summary>Gets the user name.</summary>
    public string UserName { get; } = userName;

    /// <summary>Gets the password.</summary>
    public ReadOnlyMemory<byte> Password { get; } = password;

    /// <inheritdoc />
    public void Dispose() => CryptographicOperations.ZeroMemory(password);
}
