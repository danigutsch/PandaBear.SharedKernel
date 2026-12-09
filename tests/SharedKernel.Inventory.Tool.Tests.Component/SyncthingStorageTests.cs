using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks that synchronized data is never claimed or modified on a mismatched native storage root.</summary>
public sealed class SyncthingStorageTests
{
    /// <summary>Gets whether native directory permissions and the Linux guest shell are available.</summary>
    public static bool Linux => OperatingSystem.IsLinux();

    [Theory(SkipUnless = nameof(Linux), Skip = "The native guest storage check requires Linux.")]
    [InlineData(true, "1000:1000", "750", true, true)]
    [InlineData(true, "1000:1000", "550", true, false)]
    [InlineData(true, "0:0", "755", true, false)]
    [InlineData(false, "1000:1000", "750", false, true)]
    [InlineData(false, "1000:1000", "750", true, false)]
    [InlineData(false, "0:0", "755", false, false)]
    public async Task Storage_claim_requires_a_writable_service_owner_and_preserves_every_existing_file(bool claimed, string owner, string mode, bool populated, bool allowed)
    {
        using var root = new TemporaryDirectory();
        var data = Path.Join(root.Path, "store");
        Directory.CreateDirectory(data);
        var sentinel = Path.Join(data, "existing");
        var token = TestContext.Current.CancellationToken;
        if (populated)
        {
            await File.WriteAllTextAsync(sentinel, "retain", token);
        }

        // The unprivileged fixture supplies uid/gid only. The actual mode, file contents and empty-directory checks use the filesystem.
        const string inspect = GuestServiceFiles.Files + "\n" + """
            state=$1; data=$1/store; service_owner=$2; marker=$3
            trusted_tree() { [ ! -L "$1" ]; }
            read_marker() { printf '%s' "$marker"; }
            stat() { if [ "$2" = '%u:%g' ]; then printf '%s' "$service_owner"; else command stat "$@"; fi; }
            chmod "$4" -- "$data"
            trap 'chmod 0700 -- "$data"' EXIT
            check_layout sync syncthing "$data"
            """;
        var command = ServiceGuest.Script(inspect, [root.Path, owner, claimed ? "syncthing:" + data : "-", mode]);
        var readback = await new BoundedProcessRunner().Capture(command, ReadOnlyMemory<byte>.Empty, 128, 128, token);

        var accepted = readback.ExitCode == 0;
        accepted.ShouldBe(allowed);
        if (populated)
        {
            var retained = await File.ReadAllTextAsync(sentinel, token);
            retained.ShouldBe("retain");
        }
    }
}
