using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>
/// Tests the three installation paths a consumer composes from the shared operations: a raw executable, an executable
/// that is one member of a compressed archive, and a complete directory tree.
/// </summary>
public sealed class PinnedAssetInstallationTests : IDisposable
{
    private readonly TemporaryDirectory _home = new();
    private readonly ScriptedDownloads _downloads = new();
    private readonly HttpClient _client;
    private readonly PinnedAssetInstaller _installer;

    /// <summary>Creates an installer whose home is an empty temporary directory.</summary>
    public PinnedAssetInstallationTests()
    {
        _client = new HttpClient(_downloads, disposeHandler: false);
        _installer = new PinnedAssetInstaller(_client, _home.Path);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _downloads.Dispose();
        _home.Dispose();
    }

    [Fact]
    public async Task Apply_installs_every_kind_of_asset_and_the_second_plan_is_empty_without_a_request()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var manifest = await PinnedAssetManifest.Create(ct);
        _downloads.Serve(PinnedAssetManifest.RawTool).Serve(PinnedAssetManifest.MemberArchive).Serve(PinnedAssetManifest.TreeArchive);
        var firstPlan = await _installer.Plan(manifest, ct);
        var requestsAfterFirstPlan = _downloads.Requests;

        // Act
        var installed = await _installer.Apply(manifest, ct);
        var requestsAfterApply = _downloads.Requests;
        var secondPlan = await _installer.Plan(manifest, ct);
        var reapplied = await _installer.Apply(manifest, ct);
        var member = await File.ReadAllTextAsync(Path.Combine(_home.Path, ".local", "bin", "member"), ct);

        // Assert
        firstPlan.Select(static asset => asset.Target).ToArray().ShouldBe([".local/bin/raw", ".local/bin/member", ".local/share/theme"]);
        requestsAfterFirstPlan.ShouldBe(0);
        installed.ShouldBe(3);
        requestsAfterApply.ShouldBe(3);
        secondPlan.ShouldBeEmpty();
        reapplied.ShouldBe(0);
        _downloads.Requests.ShouldBe(3);
        member.ShouldBe("member tool");
        TarFixture.Paths(_home.Path).ShouldBe(
        [
            ".local", ".local/bin", ".local/bin/member", ".local/bin/raw",
            ".local/share", ".local/share/theme", ".local/share/theme/lib", ".local/share/theme/lib/theme.txt", ".local/share/theme/run.sh",
        ]);
    }

    [Fact]
    public async Task Download_that_differs_from_its_pin_installs_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var manifest = await PinnedAssetManifest.Create(ct);
        _downloads.Serve(Encoding.UTF8.GetBytes("tampered"));
        Func<Task> apply = async () => await _installer.Apply(manifest, ct);

        // Act
        await apply.ShouldThrow<InvalidDataException>();
        var stillPending = await _installer.Plan(manifest, ct);

        // Assert
        TarFixture.Paths(_home.Path).ShouldBeEmpty();
        stillPending.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Drift_in_an_executable_and_in_a_tree_is_planned_and_repaired_on_apply()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var manifest = await PinnedAssetManifest.Create(ct);
        _downloads.Serve(PinnedAssetManifest.RawTool).Serve(PinnedAssetManifest.MemberArchive).Serve(PinnedAssetManifest.TreeArchive)
            .Serve(PinnedAssetManifest.RawTool).Serve(PinnedAssetManifest.TreeArchive);
        await _installer.Apply(manifest, ct);
        await File.WriteAllTextAsync(Path.Combine(_home.Path, ".local", "bin", "raw"), "changed", ct);
        await File.WriteAllTextAsync(Path.Combine(_home.Path, ".local", "share", "theme", "added.txt"), "added", ct);

        // Act
        var drift = await _installer.Plan(manifest, ct);
        var repaired = await _installer.Apply(manifest, ct);
        var afterRepair = await _installer.Plan(manifest, ct);

        // Assert
        drift.Select(static asset => asset.Target).ToArray().ShouldBe([".local/bin/raw", ".local/share/theme"]);
        repaired.ShouldBe(2);
        afterRepair.ShouldBeEmpty();
        File.Exists(Path.Combine(_home.Path, ".local", "share", "theme", "added.txt")).ShouldBeFalse();
        Directory.GetDirectories(Path.Combine(_home.Path, ".local", "share")).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Tree_that_differs_from_its_pin_after_extraction_is_not_installed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        PinnedAsset tree = new(".local/share/theme", new("https://releases.test/theme.tar.gz"), PinnedAssetManifest.TreeArchiveSha256, new string('0', 64), StripComponents: 1);
        _downloads.Serve(PinnedAssetManifest.TreeArchive);
        Func<Task> apply = async () => await _installer.Apply([tree], ct);

        // Act
        await apply.ShouldThrow<InvalidDataException>();

        // Assert
        TarFixture.Paths(_home.Path).ShouldBeEmpty();
    }
}
