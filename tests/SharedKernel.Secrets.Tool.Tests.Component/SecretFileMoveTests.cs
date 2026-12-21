using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Verifies the browser's ciphertext move against the repository and its actual creation rules.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SecretFileMoveTests
{
    [Fact]
    public async Task Rename_keeps_the_entire_encrypted_document_and_removes_its_old_name()
    {
        // Arrange
        using var repository = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        const string source = "secrets/old.sops.yaml";
        const string target = "secrets/new.sops.yml";
        string encrypted = TestRecipients.Yaml([TestRecipients.First]);
        WriteFile(repository.Path, source, encrypted);
        var engine = Engine(repository.Path);

        // Act
        var moved = await engine.MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        moved.IsSuccess.ShouldBeTrue(moved.ErrorDetails?.Detail);
        moved.Value.ShouldBe(target);
        string actual = await ReadText(repository.Path, target);
        actual.ShouldBe(encrypted);
        File.Exists(Path.Combine(repository.Path, source)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("raw.age", "secrets/new.age")]
    [InlineData("secrets/raw.age", "elsewhere.age")]
    [InlineData("secrets/raw.age", "secrets/new.age")]
    [InlineData("raw.age", "../outside.age")]
    [InlineData("raw.age", ".git/hidden.age")]
    [InlineData("raw.age", "missing/absent.age")]
    [InlineData("raw.age", "new.sops.json")]
    [InlineData("raw.age", "raw.age")]
    [InlineData("raw.age", "ordinary.txt")]
    [InlineData("raw.age", "unprintable\n.age")]
    [InlineData("raw.age", "other.sops.ini")]
    public async Task Raw_age_refuses_a_rule_at_either_end_and_invalid_destinations(string source, string destination)
    {
        // Arrange
        using var repository = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        Directory.CreateDirectory(Path.Join(repository.Path, "secrets"));
        Directory.CreateDirectory(Path.Join(repository.Path, ".git"));
        const string ciphertext = "age-encryption.org/v1\nfixture";
        WriteFile(repository.Path, source, ciphertext);

        // Act
        var result = await Engine(repository.Path).MoveFile(source, destination, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        string original = await ReadText(repository.Path, source);
        original.ShouldBe(ciphertext);
        File.Exists(Path.Join(repository.Path, source + ".moving")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Sops_move_uses_first_matching_rules_and_the_exact_file_recipients(int policyChange)
    {
        // Arrange
        using var repository = CreateRepository(null);
        string first = TestRecipients.First;
        string second = TestRecipients.Second;
        string targetRecipients = policyChange == 1 ? $"\"{first}\"" : $"\"{second}\",\"{first}\"";
        int targetMinimum = policyChange == 2 ? 2 : 1;
        string config = $$"""
            {"version":1,"creationRules":[
              {"pathRegex":"^target/","recipients":[{{targetRecipients}}],"minimumRecipients":{{targetMinimum}}},
              {"pathRegex":"^(source|target)/","recipients":["{{first}}","{{second}}"],"minimumRecipients":1}]}
            """;
        const string source = "source/current.sops.json";
        const string target = "target/new.sops.json";
        string encrypted = TestRecipients.Json(policyChange == 3 ? [first] : [first, second]);
        WriteFile(repository.Path, source, encrypted);
        WriteFile(repository.Path, SecretsConfigurationFile.RelativePath, config);
        Directory.CreateDirectory(Path.Join(repository.Path, "target"));

        // Act
        var result = await Engine(repository.Path).MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(policyChange == 0);
        string actual = await ReadText(repository.Path, policyChange == 0 ? target : source);
        actual.ShouldBe(encrypted);
        File.Exists(Path.Join(repository.Path, policyChange == 0 ? source : target)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_collision_keeps_both_files_then_a_retry_moves_the_original()
    {
        // Arrange
        using var repository = CreateRepository(null);
        const string source = "archive.age";
        const string destination = "new/archive.age";
        const string original = "-----BEGIN AGE ENCRYPTED FILE-----\r\nfixture";
        WriteFile(repository.Path, source, original);
        WriteFile(repository.Path, destination, "incumbent");
        var engine = Engine(repository.Path);
        var token = TestContext.Current.CancellationToken;

        // Act
        var refused = await engine.MoveFile(source, destination, token);
        string stillSource = await ReadText(repository.Path, source);
        string stillDestination = await ReadText(repository.Path, destination);
        File.Delete(Path.Join(repository.Path, destination));
        var moved = await engine.MoveFile(source, destination, token);
        var again = await engine.MoveFile(source, destination, token);

        // Assert
        refused.IsFailure.ShouldBeTrue();
        stillSource.ShouldBe(original);
        stillDestination.ShouldBe("incumbent");
        moved.IsSuccess.ShouldBeTrue(moved.ErrorDetails?.Detail);
        again.IsFailure.ShouldBeTrue();
        string actual = await ReadText(repository.Path, destination);
        actual.ShouldBe(original);
    }

    [Fact]
    public async Task A_destination_beyond_the_supported_path_length_refuses_before_mutation()
    {
        // Arrange
        using var root = CreateRepository(null);
        const string file = "original.age";
        const string envelope = "age-encryption.org/v1\nfixture";
        WriteFile(root.Path, file, envelope);

        // Act
        var result = await Engine(root.Path).MoveFile(file, new string('a', EncryptedFilePath.MaxLength) + ".age", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var original = await ReadText(root.Path, file);
        original.ShouldBe(envelope);
    }

    [Fact]
    public async Task Empty_encrypted_file_is_left_for_recovery_and_can_be_replaced_before_retry()
    {
        // Arrange
        using var root = CreateRepository(null);
        const string file = "placeholder.age";
        const string destination = "new.age";
        WriteFile(root.Path, file, string.Empty);
        var repository = Engine(root.Path);
        var token = TestContext.Current.CancellationToken;

        // Act
        var refused = await repository.MoveFile(file, destination, token);

        // Assert
        refused.IsFailure.ShouldBeTrue();
        new FileInfo(Path.Join(root.Path, file)).Length.ShouldBe(0);
        File.Exists(Path.Join(root.Path, destination)).ShouldBeFalse();
        const string envelope = "-----BEGIN AGE ENCRYPTED FILE-----\nfixture";
        WriteFile(root.Path, file, envelope);
        var retried = await repository.MoveFile(file, destination, token);
        retried.IsSuccess.ShouldBeTrue();
        var moved = await ReadText(root.Path, destination);
        moved.ShouldBe(envelope);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Malformed_or_oversized_sops_metadata_does_not_move_the_source(bool oversized)
    {
        // Arrange
        using var root = CreateRepository(TestRecipients.Config(1, TestRecipients.First));
        const string source = "secrets/old.sops.json";
        const string target = "secrets/new.sops.json";
        WriteFile(root.Path, source, "{}");
        string path = Path.Join(root.Path, source);
        if (oversized)
        {
            using var stream = File.OpenWrite(path);
            stream.SetLength((16L * 1024 * 1024) + 1);
        }

        long size = new FileInfo(path).Length;

        // Act
        var moved = await Engine(root.Path).MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        moved.IsFailure.ShouldBeTrue();
        new FileInfo(path).Length.ShouldBe(size);
        File.Exists(Path.Join(root.Path, target)).ShouldBeFalse();
        File.Exists(path + ".moving").ShouldBeFalse();
    }

    [Fact]
    public async Task An_unreadable_policy_and_a_plaintext_age_candidate_stay_in_place()
    {
        // Arrange
        using var repository = CreateRepository("invalid");
        const string source = "file.age";
        var engine = Engine(repository.Path);
        var token = TestContext.Current.CancellationToken;
        WriteFile(repository.Path, source, "age-encryption.org/v1\nfixture");

        // Act
        var invalidPolicy = await engine.MoveFile(source, "new.age", token);
        File.Delete(Path.Join(repository.Path, SecretsConfigurationFile.RelativePath));
        WriteFile(repository.Path, source, "fixture only");
        var invalidAge = await engine.MoveFile(source, "new.age", token);

        // Assert
        invalidPolicy.IsFailure.ShouldBeTrue();
        invalidAge.IsFailure.ShouldBeTrue();
        File.Exists(Path.Join(repository.Path, source)).ShouldBeTrue();
        File.Exists(Path.Join(repository.Path, "new.age")).ShouldBeFalse();
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.UnixFiles), Skip = RealPrograms.NoUnixFilesReason)]
    public async Task Symbolic_source_destination_and_directory_links_are_rejected()
    {
        // Arrange
        using var repository = CreateRepository(null);
        using var other = CreateRepository(null);
        const string ciphertext = "age-encryption.org/v1\nfixture";
        WriteFile(repository.Path, "first.age", ciphertext);
        WriteFile(other.Path, "external.age", ciphertext);
        File.CreateSymbolicLink(Path.Join(repository.Path, "alias.age"), Path.Join(other.Path, "external.age"));
        File.CreateSymbolicLink(Path.Join(repository.Path, "dangling.age"), Path.Join(other.Path, "absent.age"));
        Directory.CreateSymbolicLink(Path.Join(repository.Path, "linked"), other.Path);
        var engine = Engine(repository.Path);
        var token = TestContext.Current.CancellationToken;

        // Act
        var alias = await engine.MoveFile("alias.age", "new.age", token);
        var dangling = await engine.MoveFile("first.age", "dangling.age", token);
        var outside = await engine.MoveFile("first.age", "linked/new.age", token);

        // Assert
        alias.IsFailure.ShouldBeTrue();
        dangling.IsFailure.ShouldBeTrue();
        outside.IsFailure.ShouldBeTrue();
        string actual = await ReadText(repository.Path, "first.age");
        actual.ShouldBe(ciphertext);
        File.Exists(Path.Join(other.Path, "new.age")).ShouldBeFalse();
        new FileInfo(Path.Join(repository.Path, "dangling.age")).LinkTarget.ShouldNotBeNull();
    }

    [Theory(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.FifoAvailable), Skip = RealPrograms.FifoUnavailableReason)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_fifo_as_source_or_rule_file_returns_promptly_without_mutation(bool policy)
    {
        // Arrange
        using var repository = CreateRepository(null);
        Directory.CreateDirectory(Path.Join(repository.Path, ".config"));
        string candidate = Path.Join(repository.Path, "first.age");
        if (policy)
        {
            WriteFile(repository.Path, "first.age", "age-encryption.org/v1\nfixture");
        }

        string fifo = policy ? Path.Join(repository.Path, SecretsConfigurationFile.RelativePath) : candidate;
        var token = TestContext.Current.CancellationToken;
        using var made = await new SystemToolRunner().Run(new ToolRequest("/usr/bin/mkfifo", [fifo]), token);

        // Act
        var result = await Engine(repository.Path).MoveFile("first.age", "new.age", token).WaitAsync(TimeSpan.FromSeconds(5), token);

        // Assert
        made.ExitCode.ShouldBe(0);
        result.IsFailure.ShouldBeTrue();
        File.Exists(candidate).ShouldBeTrue();
        File.Exists(Path.Join(repository.Path, "new.age")).ShouldBeFalse();
        File.Exists(candidate + ".moving").ShouldBeFalse();
    }
}
