namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>A temporary directory with two throwaway age keys and the real sops adapter, which owns the directory's cleanup.</summary>
internal sealed class RealSopsScenario : IDisposable
{
    private RealSopsScenario(TemporaryDirectory directory, (AgeIdentityRef Identity, AgeRecipient Recipient) a, (AgeIdentityRef Identity, AgeRecipient Recipient) b)
    {
        Directory = directory;
        IdentityA = a.Identity;
        RecipientA = a.Recipient;
        IdentityB = b.Identity;
        RecipientB = b.Recipient;
    }

    /// <summary>Gets the directory that holds the keys and files.</summary>
    public TemporaryDirectory Directory { get; }

    /// <summary>Gets the real sops adapter.</summary>
    public ProcessSopsTool Sops { get; } = RealTools.Sops();

    /// <summary>Gets the identity of the first key.</summary>
    public AgeIdentityRef IdentityA { get; }

    /// <summary>Gets the recipient of the first key.</summary>
    public AgeRecipient RecipientA { get; }

    /// <summary>Gets the identity of the second key.</summary>
    public AgeIdentityRef IdentityB { get; }

    /// <summary>Gets the recipient of the second key.</summary>
    public AgeRecipient RecipientB { get; }

    /// <summary>Generates two keys, a.txt and b.txt, in a new temporary directory.</summary>
    public static async Task<RealSopsScenario> WithTwoKeys(CancellationToken cancellationToken)
    {
        var directory = new TemporaryDirectory();
        var a = await RealTools.NewKey(directory.Path, "a.txt", cancellationToken);
        var b = await RealTools.NewKey(directory.Path, "b.txt", cancellationToken);
        return new RealSopsScenario(directory, a, b);
    }

    /// <summary>Encrypts <paramref name="yaml"/> to the first key into <paramref name="fileName"/> in the directory and returns its path.</summary>
    public async Task<string> EncryptedToA(string fileName, string yaml, CancellationToken cancellationToken)
    {
        var file = Path.Combine(Directory.Path, fileName);
        await RealTools.EncryptToFile(Sops, file, AgeRecipientSet.Create([RecipientA]).ShouldBeSuccess(), yaml, cancellationToken);
        return file;
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Dispose();
}
