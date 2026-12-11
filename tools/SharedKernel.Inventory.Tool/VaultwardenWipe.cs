using System.Security.Cryptography;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Overwrites secret buffers and lets a test observe that it happened, without reflection.</summary>
internal static class VaultwardenWipe
{
    private static readonly AsyncLocal<Action<byte[]>?> Observer = new();

    /// <summary>Overwrites the buffer with zeros, then hands it to the observer of the current flow.</summary>
    /// <param name="buffer">The buffer.</param>
    internal static void Zero(byte[] buffer)
    {
        CryptographicOperations.ZeroMemory(buffer);
        Observer.Value?.Invoke(buffer);
    }

    /// <summary>Overwrites the key, then hands the observer a copy of what the key holds afterwards.</summary>
    /// <param name="key">The key.</param>
    internal static void Release(BitwardenKey key)
    {
        key.Dispose();
        Observer.Value?.Invoke(key.Bytes.ToArray());
    }

    /// <summary>Starts recording every buffer that the current flow overwrites. Disposing stops recording.</summary>
    /// <param name="observe">Receives each buffer after it was overwritten.</param>
    internal static IDisposable Watch(Action<byte[]> observe)
    {
        Observer.Value = observe;
        return new Stop();
    }

    private sealed class Stop : IDisposable
    {
        public void Dispose() => Observer.Value = null;
    }
}
