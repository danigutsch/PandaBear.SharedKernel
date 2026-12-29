using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// The key of the client. Nobody can type a passphrase for the helper, so the key has none, and only the access list protects it. A present key is
/// never replaced.
/// </summary>
/// <param name="path">The absolute path of the private key.</param>
/// <param name="host">The host.</param>
/// <param name="runner">Runs <c>ssh-keygen.exe</c>.</param>
internal sealed class EnginePipeKey(string path, IEnginePipeHost host, IProcessRunner runner)
{
    private static readonly string KeyGenerator = Path.Join(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe");

    /// <summary>Returns the Base64 text of the public key, or <see langword="null"/> when there is no key.</summary>
    /// <exception cref="InvalidOperationException">Another account can use the key, or the key is not an ed25519 key without a passphrase.</exception>
    public async Task<string?> Read(CancellationToken cancellationToken)
    {
        if (!Path.Exists(path) && new FileInfo(path).LinkTarget is null)
        {
            return null;
        }

        host.RequireClosed(path);
        var output = await runner.Run(HostProgram.StartInfo(KeyGenerator, "-y", "-P", string.Empty, "-f", path), null, cancellationToken).ConfigureAwait(false);
        var line = output.StandardOutput.Trim();
        return output.ExitCode == 0 && line.StartsWith(SshText.Ed25519 + " ", StringComparison.Ordinal) && SshText.EntryKey(line) is { } key
            ? key
            : throw new InvalidOperationException(
                $"{path} is not an ed25519 key that opens without a passphrase, which the pipe needs. Name another identityFile, and the command creates a key there.");
    }

    /// <summary>Creates the key.</summary>
    /// <exception cref="InvalidOperationException">There is a key already, or the new one cannot be used.</exception>
    public async Task Create(CancellationToken cancellationToken)
    {
        host.EnsureDirectory(Path.GetDirectoryName(path)!);

        // WHY: ssh-keygen asks before it replaces a key, and its closed standard input is no answer. This check only has the better message.
        if (Path.Exists(path))
        {
            throw new InvalidOperationException($"{path} appeared after it was read, and was kept. Run the command again.");
        }

        _ = await HostProgram.Output(
            runner,
            HostProgram.StartInfo(KeyGenerator, "-q", "-t", "ed25519", "-N", string.Empty, "-C", EnginePipeDistribution.Comment, "-f", path),
            "ssh-keygen",
            cancellationToken).ConfigureAwait(false);
        _ = await Read(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException($"ssh-keygen did not create {path}.");
    }
}
