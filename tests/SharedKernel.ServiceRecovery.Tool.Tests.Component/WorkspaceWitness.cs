namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Owns the synthetic controller workspace while a test changes its marker or staging path.</summary>
internal sealed class WorkspaceWitness : IDisposable
{
    /// <summary>Creates and releases the initial controller operation so the test can simulate an interrupted retry.</summary>
    internal WorkspaceWitness(string identity)
    {
        using var stage = PlaintextWorkspace.Open("test-retry", identity);
        DirectoryPath = stage.DirectoryPath;
    }

    /// <summary>Gets the released staging path.</summary>
    internal string DirectoryPath { get; }

    /// <summary>Gets the private directory that owns the marker and lease.</summary>
    internal string Parent => Path.GetDirectoryName(DirectoryPath)!;

    /// <inheritdoc />
    public void Dispose()
    {
        if (new DirectoryInfo(DirectoryPath).LinkTarget is not null)
        {
            Directory.Delete(DirectoryPath);
        }

        Directory.Delete(Parent, true);
    }
}
