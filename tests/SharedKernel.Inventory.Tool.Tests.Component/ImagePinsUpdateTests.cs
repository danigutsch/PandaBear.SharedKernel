using System.Runtime.Versioning;
using System.Text;
using static SharedKernel.Inventory.Tool.Tests.Component.ImagesDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves <c>images pins update</c>: it writes the digest that the registry serves into the text of the file, never moves a tag and never overwrites a digest unasked.</summary>
public sealed class ImagePinsUpdateTests
{
    private const string File = AppCompose;

    [Fact]
    public async Task A_reference_without_a_digest_gets_the_served_one_and_comments_and_other_lines_stay()
    {
        // Arrange
        using var f = ImagesFixture.UnpinnedWebServed();
        var original = f.Read(File);

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"OK PINNED {File}:4 {Web}:1.2.3 -> {Digest('a')}", StringComparison.Ordinal);
        f.Read(File).ShouldBe(original.Replace($"{Web}:1.2.3", $"{Web}:1.2.3@{Digest('a')}", StringComparison.Ordinal));
        f.Read(File).ShouldContain("# Why these images.", StringComparison.Ordinal);
        var verified = await f.Run("pins verify", Pins(ComposeSource(File)));
        verified.ShouldNotLeakSecrets();
        verified.ExitCode.ShouldBe(0);
        var again = f.Read(File);
        var repeated = await f.Run("pins update", Pins(ComposeSource(File)));
        repeated.ShouldNotLeakSecrets();
        repeated.ExitCode.ShouldBe(0);
        f.Read(File).ShouldBe(again);
        f.Registry.Requests.ShouldNotContain(request => !request.StartsWith("GET ", StringComparison.Ordinal) && !request.StartsWith("HEAD ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_digest_that_differs_is_reported_and_kept_until_the_drift_is_adopted()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('b'));
        var original = Compose($"web={Pinned("web", "1.2.3", 'a')}");
        f.Write(File, original);

        // Act
        var refused = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(1);
        refused.Output.ShouldContain("FAIL DRIFT", StringComparison.Ordinal);
        f.Read(File).ShouldBe(original);
        var adopted = await f.Run("pins update", Pins(ComposeSource(File)), "--adopt-drift");
        adopted.ShouldNotLeakSecrets();
        adopted.ExitCode.ShouldBe(0, adopted.Output);
        adopted.Output.ShouldContain($"OK REPINNED {File}:4 {Web}:1.2.3: {Digest('a')} -> {Digest('b')}", StringComparison.Ordinal);
        f.Read(File).ShouldContain($"{Web}:1.2.3@{Digest('b')}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_floating_tag_is_refused_and_an_unreachable_or_gone_tag_writes_nothing()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "latest", Digest('a'));
        var original = Compose($"web={Web}:latest", $"db=registry.example.test/team/db:2.0.0");
        f.Write(File, original);

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL REFUSED {File}:4 {Web}:latest: tag 'latest' floats", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL GONE", StringComparison.Ordinal);
        f.Read(File).ShouldBe(original);
    }

    [Fact]
    public async Task A_catalog_tag_is_written_quoted_and_a_quoted_compose_reference_keeps_its_quotes_a_containerfile_line_is_rewritten_in_place()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Registry.Serve("registry.example.test/team/dns", "3.4.5", Digest('b'));
        f.Registry.Serve("registry.example.test/team/base", "4.5.6", Digest('c'));
        f.Write(File, $"services:\n  web:\n    image: '{Web}:1.2.3' # keep\n");
        f.Write("catalog.yml", "apps:\n  - values:\n      image:\n        repository: registry.example.test/team/dns\n        tag: 3.4.5  # why\n        pull: missing\n");
        f.Write("Containerfile", "# base\nFROM registry.example.test/team/base:4.5.6 AS build\nRUN true\n");

        // Act
        var sources = ComposeSource(File) + "\n    - kind: catalog\n      file: catalog.yml\n    - kind: containerfile\n      file: Containerfile";
        var updated = await f.Run("pins update", Pins(sources));

        // Assert
        updated.ShouldNotLeakSecrets();
        updated.ExitCode.ShouldBe(0);
        f.Read(File).ShouldBe($"services:\n  web:\n    image: '{Web}:1.2.3@{Digest('a')}' # keep\n");
        f.Read("catalog.yml").ShouldContain($"        tag: \"3.4.5@{Digest('b')}\"  # why\n        pull: missing\n", StringComparison.Ordinal);
        f.Read("Containerfile").ShouldBe($"# base\nFROM registry.example.test/team/base:4.5.6@{Digest('c')} AS build\nRUN true\n");
    }

    [Fact]
    public async Task A_byte_order_mark_and_windows_line_endings_survive_a_rewrite()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        var path = Path.Join(f.Directory, "compose.yaml");

        // Act
        await System.IO.File.WriteAllBytesAsync(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes($"services:\r\n  web:\r\n    image: {Web}:1.2.3\r\n")], TestContext.Current.CancellationToken);
        var updated = await f.Run("pins update", Pins(ComposeSource("compose.yaml")));

        // Assert
        updated.ShouldNotLeakSecrets();
        updated.ExitCode.ShouldBe(0);
        var rewritten = await System.IO.File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        rewritten.ShouldBe([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes($"services:\r\n  web:\r\n    image: {Web}:1.2.3@{Digest('a')}\r\n")]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_file_keeps_its_unix_permissions()
    {
        // Arrange
        using var f = ImagesFixture.UnpinnedWebServed();
        var path = Path.Join(f.Directory, File);
        System.IO.File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        // Act, Assert
        var updated = await f.Run("pins update", Pins(ComposeSource(File)));
        updated.ShouldNotLeakSecrets();
        updated.ExitCode.ShouldBe(0);
        System.IO.File.GetUnixFileMode(path).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    [Fact]
    public async Task An_update_that_leaves_one_image_with_two_digests_fails_naming_both()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('b'));
        f.Write("compose/app/compose.yaml", Compose($"web={Web}:1.2.3"));
        f.Write("compose/standby/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource("compose/app/compose.yaml") + "\n" + ComposeSource("compose/standby/compose.yaml")));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL DRIFT compose/standby/compose.yaml:4", StringComparison.Ordinal);
        result.Output.ShouldContain($"FAIL CONFLICT {Web}:1.2.3 is pinned to different digests: compose/app/compose.yaml:4 pins {Digest('b')}; compose/standby/compose.yaml:4 pins {Digest('a')}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_walk_that_finds_nothing_updates_nothing_and_fails()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, "services: {}\n");

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no image reference was found", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_changes_while_the_registry_is_read_is_not_overwritten()
    {
        // Arrange
        using var f = ImagesFixture.UnpinnedWebServed();
        var edited = Compose($"web={Web}:1.2.3") + "# edited meanwhile\n";
        f.Registry.OnRequest = () => System.IO.File.WriteAllText(Path.Join(f.Directory, File), edited);

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL WRITE {File}: the file was not changed. The file changed while the tool ran.", StringComparison.Ordinal);
        f.Read(File).ShouldBe(edited);
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_file_that_cannot_be_written_is_reported_without_its_path_and_is_left_as_it_was()
    {
        // Arrange
        using var f = ImagesFixture.UnpinnedWebServed();
        var original = f.Read(File);
        using var locked = new ReadOnlyDirectory(Path.Join(f.Directory, "compose", "app"));

        // Act
        var result = await f.Run("pins update", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL WRITE {File}: the file was not changed. The file cannot be written.", StringComparison.Ordinal);
        f.Read(File).ShouldBe(original);
    }
}
