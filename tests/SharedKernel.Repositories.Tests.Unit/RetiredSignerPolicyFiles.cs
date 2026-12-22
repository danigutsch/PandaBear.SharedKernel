using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>A disposable allowed signers file and synthetic public keys.</summary>
internal sealed class RetiredSignerPolicyFiles : IDisposable
{
    private const string HardwareType = "sk-ssh-ed25519@openssh.com";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("retired-signer-");

    /// <summary>Creates the directory and the keys.</summary>
    public RetiredSignerPolicyFiles()
    {
        Key = CreateKey("ed25519");
        using var wire = new MemoryStream();
        foreach (var field in new[] { Encoding.ASCII.GetBytes(HardwareType), new byte[32], "ssh:fixture"u8.ToArray() })
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
            wire.Write(length);
            wire.Write(field);
        }

        HardwareKey = HardwareType + " " + Convert.ToBase64String(wire.ToArray());
    }

    /// <summary>A generated Ed25519 public key, as <c>type base64</c>.</summary>
    public string Key { get; }

    /// <summary>A synthetic security-key public key, as <c>type base64</c>.</summary>
    public string HardwareKey { get; }

    /// <summary>The allowed signers file.</summary>
    public string SignersPath => Path.Join(_directory.FullName, "allowed_signers");

    /// <summary>The retired public key file.</summary>
    public string PublicKeyPath => Path.Join(_directory.FullName, "selected.pub");

    /// <summary>Returns a path in the directory.</summary>
    public string PathOf(string name) => Path.Join(_directory.FullName, name);

    /// <summary>Generates a key of the type and returns its public part.</summary>
    public string CreateKey(string type)
    {
        var path = PathOf(Guid.NewGuid().ToString("N"));
        var start = new ProcessStartInfo("/usr/bin/ssh-keygen") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in (string[])["-q", "-t", type, "-N", "", "-C", "", "-f", path])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        process.ExitCode.ShouldBe(0);
        return File.ReadAllText(path + ".pub").Trim();
    }

    /// <summary>Runs the verifier over the files.</summary>
    public async Task<(int ExitCode, string Output, string Error)> Verify(DateOnly? lostBefore, string? publicKeyPath = null)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await RetiredSignerVerifier.Run(SignersPath, publicKeyPath ?? PublicKeyPath, lostBefore, output, error,
            TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Deletes the directory.</summary>
    public void Dispose() => _directory.Delete(recursive: true);
}
