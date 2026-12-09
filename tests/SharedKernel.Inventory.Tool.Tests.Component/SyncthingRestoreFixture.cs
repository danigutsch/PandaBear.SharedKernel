using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using SharedKernel.Encodings;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Enrols an ephemeral identity and writes its native files inside the private test directory.</summary>
internal static class SyncthingRestoreFixture
{
    /// <summary>Writes a native EC identity and returns the formatted ID expected by its paired peers.</summary>
    internal static string Write(string directory)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=syncthing", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(2));
        File.WriteAllText(Path.Join(directory, "key.pem"), key.ExportECPrivateKeyPem());
        File.WriteAllText(Path.Join(directory, "cert.pem"), certificate.ExportCertificatePem());
        var hash = Base32.Encode(SHA256.HashData(certificate.RawData));
        var blocks = hash.Chunk(13).Select(chars => new string(chars) + CheckDigit(chars));
        return string.Join('-', string.Concat(blocks).Chunk(7).Select(chars => new string(chars)));
    }

    private static char CheckDigit(char[] characters)
    {
        var sum = characters.Select((character, position) =>
        {
            var value = Base32.Alphabet.IndexOf(character, StringComparison.Ordinal) << (position % 2);
            return value % 32 + value / 32;
        }).Sum();
        return Base32.Alphabet[(-sum) & 31];
    }

    /// <summary>Writes native registration and three folder witnesses.</summary>
    internal static void WriteConfig(string path, string device) =>
        new XElement("configuration", new XElement("device", new XAttribute("id", device)),
            new XElement("folder", new XAttribute("id", "photos")), new XElement("folder", new XAttribute("label", "Archive")),
            new XElement("folder", new XAttribute("path", "/sync/mail"))).Save(Path.Join(path, "config.xml"));

    /// <summary>Invokes the operator command tree.</summary>
    internal static Task<(int ExitCode, string Output, string Error)> Invoke(string directory, string device, params string[] folders) =>
        InventoryCommandHarness.Invoke(["syncthing", "verify-restore", "--config-dir", directory, "--expect-device-id", device,
            .. folders.SelectMany(folder => new[] { "--expect-folder", folder })]);

    /// <summary>Requires a refusal with a redacted diagnostic.</summary>
    internal static async Task Refused(string directory, string device, params string[] folders)
    {
        var result = await Invoke(directory, device, folders);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBeEmpty();
        result.Error.Trim().ShouldBe("The restored Syncthing files do not establish the declared device and folders.");
    }
}
