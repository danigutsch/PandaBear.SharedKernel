using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds synthetic but structurally valid SSH public key lines and computes their fingerprints independently of the tool.</summary>
internal static class SshKeys
{
    /// <summary>Returns an ed25519 key line whose body is derived from <paramref name="seed"/>, optionally with a comment.</summary>
    internal static string Make(byte seed, string? comment = null)
    {
        byte[] header = [0, 0, 0, 11, .. "ssh-ed25519"u8, 0, 0, 0, 32];
        var body = Convert.ToBase64String([.. header, .. Enumerable.Repeat(seed, 32)]);
        return comment is null ? $"ssh-ed25519 {body}" : $"ssh-ed25519 {body} {comment}";
    }

    /// <summary>Returns the <c>SHA256:</c> fingerprint of a key line.</summary>
    internal static string Fingerprint(string key)
        => "SHA256:" + Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(key.Split(' ')[1]))).TrimEnd('=');
}
