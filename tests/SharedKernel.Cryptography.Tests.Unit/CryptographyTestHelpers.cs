using System.Reflection;
using System.Security.Cryptography;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Builds shapes that the production code never produces and reaches into the working buffers of a hash.</summary>
internal static class CryptographyTestHelpers
{
    /// <summary>Builds a type 2 string with a valid MAC over the given parts, whatever their lengths.</summary>
    /// <param name="key">The key whose MAC half signs the parts.</param>
    /// <param name="iv">The iv bytes.</param>
    /// <param name="cipher">The cipher bytes.</param>
    internal static string Craft(BitwardenKey key, byte[] iv, byte[] cipher)
    {
        var mac = HMACSHA256.HashData(key.Mac, [.. iv, .. cipher]);
        return $"2.{Convert.ToBase64String(iv)}|{Convert.ToBase64String(cipher)}|{Convert.ToBase64String(mac)}";
    }

    /// <summary>Overwrites one working buffer of a hash with zeros except for its first element.</summary>
    /// <param name="hash">The hash.</param>
    /// <param name="name">The private field: <c>state</c>, <c>buffer</c>, <c>message</c> or <c>work</c>.</param>
    /// <param name="first">The value of the first element.</param>
    internal static void Fill(Blake2b hash, string name, int first)
    {
        var value = typeof(Blake2b).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(hash)!;
        if (value is ulong[] words)
        {
            Array.Clear(words);
            words[0] = (ulong)first;
        }
        else
        {
            var bytes = (byte[])value;
            Array.Clear(bytes);
            bytes[0] = (byte)first;
        }
    }

    /// <summary>Runs an action while recording every buffer that Argon2id wipes.</summary>
    /// <param name="run">The action.</param>
    /// <returns>The type, length and all-zero state of each buffer at the moment it was released.</returns>
    internal static List<(Type Kind, int Length, bool Zero)> RecordWipes(Action run)
    {
        var recorded = new List<(Type, int, bool)>();
        Argon2id.WipeObserver = buffer => recorded.Add((buffer.GetType(), buffer.Length, buffer is ulong[] words ? words.All(static word => word == 0) : ((byte[])buffer).All(static b => b == 0)));
        try
        {
            run();
        }
        finally
        {
            Argon2id.WipeObserver = null;
        }

        return recorded;
    }
}
