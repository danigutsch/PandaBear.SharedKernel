using System.Text;

namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>Builds the bytes of encrypted documents for tests.</summary>
internal static class EncryptedDocuments
{
    /// <summary>A YAML document encrypted to the first test recipient.</summary>
    public static byte[] YamlForFirstRecipient() => Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First]));
}
