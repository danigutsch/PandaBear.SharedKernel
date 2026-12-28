namespace SharedKernel.Cryptography;

/// <summary>Creates protectors that are bound to a purpose.</summary>
public interface ISecretProtectorProvider
{
    /// <summary>Creates a protector for one purpose, such as the name of the table and column that stores the values. A value protected for one purpose cannot be unprotected for another.</summary>
    /// <param name="purpose">The purpose. It is not secret; it must stay the same for as long as the values are stored.</param>
    /// <returns>The protector.</returns>
    /// <exception cref="ArgumentException"><paramref name="purpose"/> is <see langword="null"/>, empty or white space.</exception>
    ISecretProtector CreateProtector(string purpose);
}
