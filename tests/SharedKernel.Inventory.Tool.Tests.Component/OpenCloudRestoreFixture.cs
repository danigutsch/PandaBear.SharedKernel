using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>opencloud restore verify</c> against a fake restored instance whose configuration directory is on disk.</summary>
internal sealed class OpenCloudRestoreFixture : IDisposable
{
    /// <summary>The content of the declared sentinel file.</summary>
    internal static readonly byte[] Sentinel = "restored sentinel content"u8.ToArray();

    private readonly OpenCloudFixture inner = new();

    /// <summary>Creates a populated instance: a login that works, drives and the sentinel file.</summary>
    internal OpenCloudRestoreFixture()
    {
        System.IO.Directory.CreateDirectory(ConfigDirectory);
        File.WriteAllText(Path.Join(ConfigDirectory, "opencloud.yaml"), Configuration(FakeOpenCloud.AdminPassword));
        inner.Server.Files["Documents/sentinel.txt"] = Sentinel;
    }

    /// <summary>Gets the fake restored instance.</summary>
    internal FakeOpenCloud Server => inner.Server;

    /// <summary>Gets the restored configuration directory.</summary>
    internal string ConfigDirectory => inner.InDirectory("config");

    /// <summary>Gets the lowercase SHA-256 of the sentinel file.</summary>
    internal static string Digest(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Builds a restored configuration that carries the given administrator password.</summary>
    internal static string Configuration(string password)
        => $"""
            token_manager:
              jwt_secret: private-jwt
            idm:
              service_user_passwords:
                admin_password: {password}
                idm_password: private-idm
            """;

    /// <summary>Builds a declaration, with optional replacements of its default lines.</summary>
    internal string Declaration(string? token = null, string? files = null, string drives = "", string server = "https://scratch.example.test:9200/")
        => $"""
            version: 1
            server: {server}
            configDir: {ConfigDirectory}
            account: admin
            {(token is null ? "" : "appTokenFile: " + token)}
            {drives}
            files:
            {files ?? $"  - path: Documents/sentinel.txt\n    sha256: {Digest(Sentinel)}"}
            """;

    /// <summary>Runs <c>restore verify</c> with a declaration text.</summary>
    internal async Task<(int Exit, string Output, string Error)> Verify(string declaration, params string[] more)
        => await inner.Run(["restore", "verify", "--site", await inner.Write("restore.yml", declaration), .. more]);

    /// <summary>Runs <c>restore verify</c> with a declaration path.</summary>
    internal async Task<(int Exit, string Output, string Error)> VerifyFile(string path) => await inner.Run("restore", "verify", "--site", path);

    /// <summary>Writes a file in the fixture directory.</summary>
    internal async Task<string> Write(string name, string content) => await inner.Write(name, content);

    /// <summary>Writes a file that only its owner can read and returns its path.</summary>
    internal async Task<string> WritePrivate(string name, string content)
    {
        var path = await inner.Write(name, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return path;
    }

    /// <summary>Gets the path of a file in the fixture directory.</summary>
    internal string InDirectory(string name) => inner.InDirectory(name);

    /// <summary>Gets the UTF-8 bytes of a text.</summary>
    internal static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Releases the fixture.</summary>
    public void Dispose() => inner.Dispose();
}
