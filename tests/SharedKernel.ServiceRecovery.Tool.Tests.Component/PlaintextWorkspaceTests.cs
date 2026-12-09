namespace SharedKernel.ServiceRecovery.Tests;

/// <summary>Proves that retry refuses unexpected ownership and keeps unrelated files when its private workspace changes.</summary>
public sealed class PlaintextWorkspaceTests
{
    [Theory]
    [InlineData("owner-content")]
    [InlineData("owner-absent")]
    [InlineData("lease-absent")]
    public void Refuses_to_clear_a_workspace_that_lost_its_ownership_record(string change)
    {
        using var root = new TemporaryDirectory();
        var identity = Path.Join(root.Path, "capture.age");
        using var workspace = new WorkspaceWitness(identity);
        var owner = Path.Join(workspace.Parent, "owner");
        if (change == "owner-content")
        {
            File.WriteAllText(owner, "unrelated");
        }
        else
        {
            File.Delete(change == "owner-absent" ? owner : Path.Join(workspace.Parent, "lease"));
        }

        Action retry = () => PlaintextWorkspace.Open("test-retry", identity).Dispose();

        retry.ShouldThrow<RecoveryException>();
    }

    [Fact]
    public void A_replaced_staging_directory_does_not_remove_the_link_destination()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var root = new TemporaryDirectory();
        var identity = Path.Join(root.Path, "restore.age");
        var outside = Directory.CreateDirectory(Path.Join(root.Path, "unrelated")).FullName;
        var retained = Path.Join(outside, "witness");
        File.WriteAllText(retained, "preserved");
        using var workspace = new WorkspaceWitness(identity);
        Directory.CreateSymbolicLink(workspace.DirectoryPath, outside);

        Action reopen = () => PlaintextWorkspace.Open("test-retry", identity).Dispose();

        reopen.ShouldThrow<RecoveryException>();
        File.ReadAllText(retained).ShouldBe("preserved");
    }
}
