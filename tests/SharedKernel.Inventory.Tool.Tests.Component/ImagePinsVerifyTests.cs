using static SharedKernel.Inventory.Tool.Tests.Component.ImagesDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves <c>images pins verify</c>: what counts as a pin, and that the registry is read, never written, and asked for the index first.</summary>
public sealed class ImagePinsVerifyTests
{
    private const string File = AppCompose;

    [Fact]
    public async Task A_reference_with_an_exact_tag_and_the_digest_the_registry_serves_passes_with_reads_only()
    {
        // Arrange
        using var f = ImagesFixture.PinnedWebServed();

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"OK {File}:4 {Web}:1.2.3 serves the pinned digest", StringComparison.Ordinal);
        f.Registry.Requests.ShouldNotContain(request => !request.StartsWith("GET ", StringComparison.Ordinal) && !request.StartsWith("HEAD ", StringComparison.Ordinal));
        var manifest = f.Registry.Requests.ShouldHaveSingleItem(request => request.Contains("/manifests/", StringComparison.Ordinal));
        manifest.ShouldStartWith("HEAD https://registry.example.test/v2/team/web/manifests/1.2.3 accept=application/vnd.oci.image.index.v1+json, application/vnd.docker.distribution.manifest.list.v2+json, application/vnd.oci.image.manifest.v1+json, application/vnd.docker.distribution.manifest.v2+json", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("latest", "tag 'latest' floats")]
    [InlineData("main", "tag 'main' floats")]
    [InlineData("17", "tag '17' is not an exact version")]
    [InlineData("9-alpine3.22", "tag '9-alpine3.22' is not an exact version")]
    [InlineData("trixie", "tag 'trixie' is not an exact version")]
    [InlineData("${VERSION}", "is built from a variable")]
    public async Task A_tag_that_is_not_an_exact_version_fails_even_beside_a_valid_digest_and_asks_no_registry(string tag, string reason)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web=\"{Web}:{tag}@{Digest('a')}\""));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL TAG {File}:4 {Web}:{tag}: ", StringComparison.Ordinal);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        f.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_floating_tag_without_a_digest_fails_and_a_repaired_reference_passes()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Write(File, Compose($"web={Web}:latest"));

        // Act, Assert
        var tagCheck = await f.Run("pins verify", Pins(ComposeSource(File)));
        tagCheck.ShouldNotLeakSecrets();
        tagCheck.Output.ShouldContain("FAIL TAG", StringComparison.Ordinal);
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        var pinned = await f.Run("pins verify", Pins(ComposeSource(File)));
        pinned.ShouldNotLeakSecrets();
        pinned.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_exact_tag_without_a_digest_fails_and_names_the_digest_the_registry_serves()
    {
        // Arrange
        using var f = ImagesFixture.UnpinnedWebServed();

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL UNPINNED {File}:4 {Web}:1.2.3: registry serves {Digest('a')}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_digest_without_a_tag_is_not_a_pin_because_nothing_says_which_version_it_pins()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web={Web}@{Digest('a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("has a digest and no tag", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_digest_the_registry_does_not_serve_for_the_tag_is_drift_naming_both_and_a_repaired_one_passes()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('b'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL DRIFT {File}:4 {Web}:1.2.3: registry serves {Digest('b')}, repo pins {Digest('a')}.", StringComparison.Ordinal);
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'b')}"));
        var pinned = await f.Run("pins verify", Pins(ComposeSource(File)));
        pinned.ShouldNotLeakSecrets();
        pinned.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("sha256:abc")]
    [InlineData("sha256:ABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCD")]
    [InlineData("sha512:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_digest_that_is_not_a_full_lowercase_sha256_is_refused_offline(string digest)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web={Web}:1.2.3@{digest}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPINNED", StringComparison.Ordinal);
        result.Output.ShouldContain("64 lowercase hexadecimal digits", StringComparison.Ordinal);
        f.Registry.Requests.ShouldBeEmpty();
        f.Transports.ShouldBe(0, "the offline lane must not even open a transport");
    }

    [Fact]
    public async Task The_same_image_pinned_to_two_digests_fails_naming_both_places_even_when_each_place_alone_is_well_formed()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/app/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        f.Write("compose/standby/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'b')}"));
        var declaration = Pins(ComposeSource("compose/app/compose.yaml") + "\n" + ComposeSource("compose/standby/compose.yaml"));

        // Act
        var result = await f.Run("pins verify", declaration, "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL CONFLICT {Web}:1.2.3 is pinned to different digests: compose/app/compose.yaml:4 pins {Digest('a')}; compose/standby/compose.yaml:4 pins {Digest('b')}", StringComparison.Ordinal);
        f.Write("compose/standby/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        var declared = await f.Run("pins verify", declaration, "--offline");
        declared.ShouldNotLeakSecrets();
        declared.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Two_different_tags_of_one_image_may_carry_two_digests()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}", $"old={Pinned("web", "1.1.0", 'b')}"));

        // Act, Assert
        var offline = await f.Run("pins verify", Pins(ComposeSource(File)), "--offline");
        offline.ShouldNotLeakSecrets();
        offline.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_exception_for_a_repository_needs_its_reason_and_accepts_a_dotted_version_after_the_leading_component()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"db={Web}:14-vectorchord0.4.3@{Digest('a')}", $"other=registry.example.test/team/other:14-vectorchord0.4.3@{Digest('a')}"));
        var extra = $"  exceptions:\n    - repository: {Web}\n      reason: upstream publishes one tag per extension version\n";

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File), extra), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain($"FAIL TAG {File}:4 {Web}:14-vectorchord0.4.3", StringComparison.Ordinal);
        result.Output.ShouldContain("registry.example.test/team/other:14-vectorchord0.4.3: tag", StringComparison.Ordinal);
        result.Output.ShouldContain($"OK {File}:4 {Web}:14-vectorchord0.4.3", StringComparison.Ordinal);
        var noReason = await f.Run("pins verify", Pins(ComposeSource(File), $"  exceptions:\n    - repository: {Web}\n"), "--offline");
        noReason.ShouldNotLeakSecrets();
        noReason.ExitCode.ShouldBe(2);
        noReason.Output.ShouldContain("Invalid images declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tag_that_is_gone_unreachable_or_answered_without_a_digest_fails_by_name()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Web, "1.2.3", Digest('a'));
        f.Registry.Refuse(Web, "1.2.3");
        f.Write(File, Compose($"web={Pinned("web", "1.2.3", 'a')}"));

        // Act, Assert
        var gone = await f.Run("pins verify", Pins(ComposeSource(File)));
        gone.ShouldNotLeakSecrets();
        gone.Output.ShouldContain($"FAIL GONE {File}:4 {Web}:1.2.3: registry answered 404 for this tag", StringComparison.Ordinal);
        f.Registry.DigestHeader = "none";
        f.Registry.Serve("registry.example.test/team/web", "1.2.4", Digest('a'));
        f.Write(File, Compose($"web={Pinned("web", "1.2.4", 'a')}"));
        var unusable = await f.Run("pins verify", Pins(ComposeSource(File)));
        unusable.ShouldNotLeakSecrets();
        unusable.Output.ShouldContain("FAIL UNUSABLE", StringComparison.Ordinal);
        f.Registry.Silent = true;
        f.Timeout = "0.2";
        f.Write(File, Compose($"web={Pinned("web", "1.2.5", 'a')}"));
        var silent = await f.Run("pins verify", Pins(ComposeSource(File)));
        silent.ShouldNotLeakSecrets();
        silent.ExitCode.ShouldBe(1);
        silent.Output.ShouldContain("FAIL UNREACHABLE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_walk_that_finds_no_reference_is_a_failure_and_so_is_a_missing_source()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, "services: {}\n");

        // Act
        var empty = await f.Run("pins verify", Pins(ComposeSource(File)), "--offline");

        // Assert
        empty.ShouldNotLeakSecrets();
        empty.ExitCode.ShouldBe(2);
        empty.Output.ShouldContain("no image reference was found", StringComparison.Ordinal);
        var missing = await f.Run("pins verify", Pins(ComposeSource("compose/none/compose.yaml")), "--offline");
        missing.ShouldNotLeakSecrets();
        missing.ExitCode.ShouldBe(2);
        missing.Output.ShouldContain("compose/none/compose.yaml: the file cannot be read. The file does not exist.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_section_that_the_declaration_lacks_proves_nothing()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.Run("pins verify", Published("record.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The declaration has no pins section, so nothing is proven.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_secret_of_a_compose_environment_reaches_the_transcript_of_a_passing_or_failing_run()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web={Web}:latest", $"db={Pinned("db", "2.0.0", 'c')}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain(Secret, StringComparison.Ordinal);
        result.Output.ShouldContain("OK", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("registry.example.test/team/web", "has no tag")]
    [InlineData("registry.example.test/team/web:1.2.3", "has no digest")]
    public async Task A_reference_without_a_tag_or_without_a_digest_is_not_pinned_even_offline(string image, string reason)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write(File, Compose($"web={image}"));

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource(File)), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
    }
}
