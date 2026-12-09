using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the native framing, exact generation membership and unchanged-on-retry contract on a test-owned tree.</summary>
public sealed class GuestAssetFilesTests
{
    /// <summary>Gets whether native Linux file and digest utilities are available.</summary>
    public static bool Linux => OperatingSystem.IsLinux();

    private const string Install = """
        set -eu
        umask 077
        trusted_tree() { if [ "$2" = yes ]; then mkdir -p -- "$1"; fi; [ ! -L "$1" ]; }
        regular() { [ ! -L "$1" ] && [ -f "$1" ]; }
        """ + "\n" + GuestAssetFiles.Operations + "\nstate=$1; shift; install_assets \"$@\"";

    [Theory(SkipUnless = nameof(Linux), Skip = "The guest requires Linux shell and filesystem utilities.")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Installs_or_reuses_a_complete_generation_and_rejects_an_extra_file_before_replacement(bool targets)
    {
        using var root = new TemporaryDirectory();
        var relative = "site-config/" + new string('b', 64);
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [relative + "/scrape.yml"] = "scrape_configs: []"u8.ToArray() };
        if (targets)
        {
            contents[relative + "/targets/example.yml"] = "[]"u8.ToArray();
        }

        var assets = new ServiceAssets(contents);
        var command = ServiceGuest.Script(Install, [root.Path, .. assets.Arguments]);
        var bytes = assets.Contents.SelectMany(value => value).ToArray();
        var native = new BoundedProcessRunner();
        var ct = TestContext.Current.CancellationToken;

        var installed = await native.Capture(command, bytes, 128, 128, ct);
        installed.ExitCode.ShouldBe(0);
        Directory.Exists(Path.Join(root.Path, relative, "targets")).ShouldBeTrue();
        var reused = await native.Capture(command, bytes, 128, 128, ct);
        reused.ExitCode.ShouldBe(0);
        var extra = Path.Join(root.Path, relative, "targets", "unreviewed");
        await File.WriteAllTextAsync(extra, "retain", ct);
        var unexpected = await native.Capture(command, bytes, 128, 128, ct);

        unexpected.ExitCode.ShouldNotBe(0);
        var retained = await File.ReadAllTextAsync(extra, ct);
        retained.ShouldBe("retain");
    }

    [Fact(SkipUnless = nameof(Linux), Skip = "The guest requires Linux shell and filesystem utilities.")]
    public async Task Blueprint_generation_rejects_modified_and_unexpected_native_inputs()
    {
        using var root = new TemporaryDirectory();
        var relative = "site-config/" + new string('a', 64);
        var assets = new ServiceAssets(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [relative + "/blueprints/users.yaml"] = "reviewed"u8.ToArray(),
            [relative + "/blueprints/clients.yaml"] = "clients"u8.ToArray()
        });
        var native = new BoundedProcessRunner();
        var ct = TestContext.Current.CancellationToken;
        var command = ServiceGuest.Script(Install, [root.Path, .. assets.Arguments]);
        var frame = assets.Contents.SelectMany(value => value).ToArray();
        var installed = await native.Capture(command, frame, 128, 128, ct);
        installed.ExitCode.ShouldBe(0);
        var reused = await native.Capture(command, frame, 128, 128, ct);
        reused.ExitCode.ShouldBe(0);
        var extra = Path.Join(root.Path, relative, "blueprints", "unexpected.yaml");
        await File.WriteAllTextAsync(extra, "retain", ct);
        var tampered = await native.Capture(command, frame, 128, 128, ct);
        tampered.ExitCode.ShouldNotBe(0);
        var retained = await File.ReadAllTextAsync(extra, ct);
        retained.ShouldBe("retain");
    }

    [Fact(SkipUnless = nameof(Linux), Skip = "The guest requires Linux shell and filesystem utilities.")]
    public async Task Truncated_or_substituted_frames_do_not_publish_any_part_of_a_generation()
    {
        using var root = new TemporaryDirectory();
        var relative = "site-config/" + new string('d', 64);
        var assets = new ServiceAssets(new Dictionary<string, byte[]>(StringComparer.Ordinal) { [relative + "/scrape.yml"] = "reviewed"u8.ToArray() });
        var command = ServiceGuest.Script(Install, [root.Path, .. assets.Arguments]);
        var native = new BoundedProcessRunner();
        foreach (var frame in new[] { "short", "modified" })
        {
            var result = await native.Capture(command, Encoding.UTF8.GetBytes(frame), 128, 128, TestContext.Current.CancellationToken);
            result.ExitCode.ShouldNotBe(0);
            Directory.Exists(Path.Join(root.Path, relative)).ShouldBeFalse();
        }
    }
}
