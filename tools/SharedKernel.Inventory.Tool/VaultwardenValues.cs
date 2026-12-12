using System.Text;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>The master password and every item value, resolved before the first request and held only for the run.</summary>
internal sealed class VaultwardenValues : IDisposable
{
    private const int MaximumLength = 65_536;

    private VaultwardenValues(byte[] password, Dictionary<string, string> items)
    {
        Password = password;
        Items = items;
    }

    /// <summary>Gets the master password as UTF-8 bytes.</summary>
    internal byte[] Password { get; }

    /// <summary>Gets the decrypted value of each item, by item name.</summary>
    internal IReadOnlyDictionary<string, string> Items { get; }

    /// <summary>Resolves every value, and reports the first one that is missing or unusable without saying what it holds.</summary>
    /// <param name="site">The declaration.</param>
    /// <param name="readVariable">Reads a named credential from the environment or the credentials document.</param>
    /// <param name="readStored">Decrypts one value of the encrypted store.</param>
    /// <param name="ct">Cancels the reads.</param>
    internal static async Task<Result<VaultwardenValues>> Resolve(VaultwardenSite site, Func<string, string?> readVariable, Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> readStored, CancellationToken ct)
    {
        var (password, failure) = await ReadPassword(site, readVariable, readStored, ct).ConfigureAwait(false);
        if (password is null)
        {
            return Result.Error<VaultwardenValues>(failure!);
        }

        try
        {
            var items = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in site.Items)
            {
                var bytes = await Stored(item.Secret, readStored, ct).ConfigureAwait(false);
                try
                {
                    var text = bytes is null ? null : Decode(bytes);
                    if (text is null)
                    {
                        return Result.Error<VaultwardenValues>($"The value of item '{item.Name}' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.");
                    }

                    items.Add(item.Name, text);
                }
                finally
                {
                    if (bytes is not null)
                    {
                        VaultwardenWipe.Zero(bytes);
                    }
                }
            }

            var result = Result.Ok(new VaultwardenValues(password, items));
            password = null;
            return result;
        }
        finally
        {
            if (password is not null)
            {
                VaultwardenWipe.Zero(password);
            }
        }
    }

    private static async Task<(byte[]? Password, string? Failure)> ReadPassword(VaultwardenSite site, Func<string, string?> readVariable,
        Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> readStored, CancellationToken ct)
    {
        if (site.PasswordVariable is { } variable)
        {
            return readVariable(variable) is { Length: > 0 } text && text.Length <= MaximumLength
                ? (Encoding.UTF8.GetBytes(text), null)
                : (null, $"The environment variable {variable} is not set; nothing was sent.");
        }

        var stored = await Stored(site.PasswordSecret!, readStored, ct).ConfigureAwait(false);
        return stored is null ? (null, "The master password could not be read from the encrypted store, or is empty; nothing was sent.") : (stored, null);
    }

    /// <inheritdoc />
    public void Dispose() => VaultwardenWipe.Zero(Password);

    /// <inheritdoc />
    public override string ToString() => "Vault values";

    private static async Task<byte[]?> Stored(string reference, Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> readStored, CancellationToken ct)
    {
        var read = await readStored(SecretRef.Create(reference).Value, ct).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return null;
        }

        using var secret = read.Value;
        return secret.Length is > 0 and <= MaximumLength ? secret.AsSpan().ToArray() : null;
    }

    private static string? Decode(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
