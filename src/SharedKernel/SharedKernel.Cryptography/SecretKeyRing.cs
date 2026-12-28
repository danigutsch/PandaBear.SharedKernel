using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Cryptography;

/// <summary>The decoded keys of secret protection. It owns the key bytes and clears them when it is disposed.</summary>
internal sealed class SecretKeyRing : IDisposable
{
    private const string KeyIdRule = "1 to 32 characters of A-Z, a-z, 0-9, '.', '_' and '-'";
    private readonly List<SecretKey> keys = [];
    private volatile bool disposed;

    private SecretKeyRing()
    {
    }

    /// <summary>Gets the key that protects new values.</summary>
    public SecretKey Current { get; private set; } = null!;

    /// <summary>Gets every key of the ring.</summary>
    public IReadOnlyList<SecretKey> Keys => keys;

    /// <summary>Decodes the keys of the options.</summary>
    /// <param name="options">The options.</param>
    /// <param name="failure">What is wrong with the options when the result is <see langword="null"/>. It names a key by its position or by its valid id, and never holds key text.</param>
    /// <returns>The ring, or <see langword="null"/> when an id is invalid or repeated, a key is not 32 bytes as Base64, or the current key id names no key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static SecretKeyRing? TryCreate(SecretProtectionOptions options, out string failure)
    {
        ArgumentNullException.ThrowIfNull(options);
        var ring = new SecretKeyRing();
        failure = ring.Load(options);
        if (failure.Length == 0)
        {
            return ring;
        }

        ring.Dispose();
        return null;
    }

    /// <summary>Finds the key that a payload names.</summary>
    /// <param name="id">The key id bytes of the payload.</param>
    /// <returns>The key, or <see langword="null"/> when the ring holds no key with that id.</returns>
    /// <exception cref="ObjectDisposedException">The ring was disposed.</exception>
    public SecretKey? Find(ReadOnlySpan<byte> id)
    {
        ThrowIfDisposed();
        foreach (var key in keys)
        {
            if (id.SequenceEqual(key.Id))
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>Refuses to use keys that were cleared.</summary>
    /// <exception cref="ObjectDisposedException">The ring was disposed.</exception>
    public void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, typeof(SecretProtectorProvider));

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
        foreach (var key in keys)
        {
            CryptographicOperations.ZeroMemory(key.Material);
        }
    }

    private string Load(SecretProtectionOptions options)
    {
        if (!SecretPayload.IsKeyId(options.CurrentKeyId))
        {
            return $"The current key id must have {KeyIdRule}.";
        }

        if (options.Keys.Count == 0)
        {
            return "At least one key is required.";
        }

        foreach (var key in options.Keys)
        {
            // WHY: An invalid id is never printed: it may be a key that was put in the wrong field.
            if (key is null || !SecretPayload.IsKeyId(key.Id))
            {
                return $"Every key needs an id with {KeyIdRule}.";
            }

            var id = Encoding.ASCII.GetBytes(key.Id);
            if (Find(id) is not null)
            {
                return $"The key id '{key.Id}' is used more than once.";
            }

            var material = new byte[SecretPayload.KeyLength];
            keys.Add(new SecretKey(id, material));
            if (!Convert.TryFromBase64String(key.Key ?? string.Empty, material, out var written) || written != SecretPayload.KeyLength)
            {
                return $"The key '{key.Id}' must be 32 bytes as Base64.";
            }
        }

        if (Find(Encoding.ASCII.GetBytes(options.CurrentKeyId)) is not { } current)
        {
            return $"The current key id '{options.CurrentKeyId}' names no key.";
        }

        Current = current;
        return string.Empty;
    }
}
