using static SharedKernel.Inventory.Tool.Tests.Component.ImagesDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves <c>images published verify</c>: every recorded digest must still be what the registry serves for its tag.</summary>
public sealed class ImagePublishedTests
{
    private const string Shell = "registry.example.test/team/ci-shell";

    [Fact]
    public async Task A_matching_record_passes_with_two_reads_and_a_changed_digest_fails_naming_both_and_passes_when_the_record_is_repaired()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.RequireToken = true;
        f.Registry.Serve(Shell, "2026.08.12-a9b3100", Digest('b'));
        f.Write("record.yml", Record(Digest('a')));

        // Act
        var drift = await f.Run("published verify", Published("record.yml"));

        // Assert
        drift.ShouldNotLeakSecrets();
        drift.ExitCode.ShouldBe(1);
        drift.Output.ShouldContain($"FAIL DRIFT {Shell}:2026.08.12-a9b3100: registry serves {Digest('b')}, record.yml records {Digest('a')}.", StringComparison.Ordinal);
        f.Write("record.yml", Record(Digest('b')));
        var repaired = await f.Run("published verify", Published("record.yml"));
        repaired.ShouldNotLeakSecrets();
        repaired.ExitCode.ShouldBe(0, repaired.Output);
        repaired.Output.ShouldContain($"OK {Shell}:2026.08.12-a9b3100", StringComparison.Ordinal);
        f.Registry.Requests.ShouldNotContain(request => !request.StartsWith("GET ", StringComparison.Ordinal) && !request.StartsWith("HEAD ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_tag_that_no_longer_exists_fails_with_the_status_and_the_recorded_digest()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("record.yml", Record(Digest('a')));

        // Act
        var result = await f.Run("published verify", Published("record.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL GONE {Shell}:2026.08.12-a9b3100: registry answered 404. The recorded digest {Digest('a')} is no longer reachable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task A_registry_that_refuses_the_reader_is_denied_and_not_gone(int status)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Registry.Serve(Shell, "2026.08.12-a9b3100", Digest('a'));
        f.Registry.ManifestStatus = status;
        f.Write("record.yml", Record(Digest('a')));

        // Act
        var result = await f.Run("published verify", Published("record.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"UNPROVEN DENIED {Shell}:2026.08.12-a9b3100: registry answered {status}", StringComparison.Ordinal);
        result.Output.ShouldNotContain("GONE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("images: []\n")]
    [InlineData("images:\n  - repository: x\n")]
    [InlineData("images: nope\n")]
    public async Task A_record_that_holds_no_usable_image_proves_nothing(string record)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("record.yml", record);

        // Act
        var result = await f.Run("published verify", Published("record.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("record.yml: the record cannot be read.", StringComparison.Ordinal);
        f.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_silent_registry_and_an_answer_without_a_digest_each_fail_by_name_and_a_missing_record_is_unreadable()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Timeout = "0.2";
        f.Registry.Serve(Shell, "2026.08.12-a9b3100", Digest('a'));
        f.Write("record.yml", Record(Digest('a')));
        f.Registry.DigestHeader = "none";

        // Act, Assert
        var verifyRun = await f.Run("published verify", Published("record.yml"));
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.Output.ShouldContain($"UNPROVEN UNUSABLE {Shell}:2026.08.12-a9b3100: the registry answered without a usable digest", StringComparison.Ordinal);
        f.Registry.Silent = true;
        var secondVerifyRun = await f.Run("published verify", Published("record.yml"));
        secondVerifyRun.ShouldNotLeakSecrets();
        secondVerifyRun.Output.ShouldContain("UNPROVEN UNREACHABLE", StringComparison.Ordinal);
        var missing = await f.Run("published verify", Published("absent.yml"));
        missing.ShouldNotLeakSecrets();
        missing.ExitCode.ShouldBe(2);
        missing.Output.ShouldContain("absent.yml: the record cannot be read. The file does not exist.", StringComparison.Ordinal);
    }
}
