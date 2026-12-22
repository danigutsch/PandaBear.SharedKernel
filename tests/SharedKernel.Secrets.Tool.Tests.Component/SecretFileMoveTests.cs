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
        using var repository = SecretsToolScenario.WithOneRecipient();
        const string source = "secrets/old.sops.yaml";
        const string target = "secrets/new.sops.yml";
        string encrypted = TestRecipients.Yaml([TestRecipients.First]);
        repository.Write(source, encrypted);
        var engine = Engine(repository.Root);

        // Act
        var moved = await engine.MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        moved.IsSuccess.ShouldBeTrue(moved.ErrorDetails?.Detail);
        moved.Value.ShouldBe(target);
        string actual = await repository.Read(target);
        actual.ShouldBe(encrypted);
        File.Exists(Path.Combine(repository.Root, source)).ShouldBeFalse();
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
        using var repository = SecretsToolScenario.WithOneRecipient();
        Directory.CreateDirectory(Path.Join(repository.Root, "secrets"));
        Directory.CreateDirectory(Path.Join(repository.Root, ".git"));
        const string ciphertext = "age-encryption.org/v1\nfixture";
        repository.Write(source, ciphertext);

        // Act
        var result = await Engine(repository.Root).MoveFile(source, destination, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        string original = await repository.Read(source);
        original.ShouldBe(ciphertext);
        File.Exists(Path.Join(repository.Root, source + ".moving")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Sops_move_uses_first_matching_rules_and_the_exact_file_recipients(int policyChange)
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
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
        repository.Write(source, encrypted);
        repository.Write(SecretsConfigurationFile.RelativePath, config);
        Directory.CreateDirectory(Path.Join(repository.Root, "target"));

        // Act
        var result = await Engine(repository.Root).MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(policyChange == 0);
        string actual = await repository.Read(policyChange == 0 ? target : source);
        actual.ShouldBe(encrypted);
        File.Exists(Path.Join(repository.Root, policyChange == 0 ? source : target)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_collision_keeps_both_files_then_a_retry_moves_the_original()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        const string source = "archive.age";
        const string destination = "new/archive.age";
        const string original = "-----BEGIN AGE ENCRYPTED FILE-----\r\nfixture";
        repository.Write(source, original);
        repository.Write(destination, "incumbent");
        var engine = Engine(repository.Root);
        var token = TestContext.Current.CancellationToken;

        // Act
        var refused = await engine.MoveFile(source, destination, token);
        string stillSource = await repository.Read(source);
        string stillDestination = await repository.Read(destination);
        File.Delete(Path.Join(repository.Root, destination));
        var moved = await engine.MoveFile(source, destination, token);
        var again = await engine.MoveFile(source, destination, token);

        // Assert
        refused.IsFailure.ShouldBeTrue();
        stillSource.ShouldBe(original);
        stillDestination.ShouldBe("incumbent");
        moved.IsSuccess.ShouldBeTrue(moved.ErrorDetails?.Detail);
        again.IsFailure.ShouldBeTrue();
        string actual = await repository.Read(destination);
        actual.ShouldBe(original);
    }

    [Fact]
    public async Task A_destination_beyond_the_supported_path_length_refuses_before_mutation()
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        const string file = "original.age";
        const string envelope = "age-encryption.org/v1\nfixture";
        root.Write(file, envelope);

        // Act
        var result = await Engine(root.Root).MoveFile(file, new string('a', EncryptedFilePath.MaxLength) + ".age", TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var original = await root.Read(file);
        original.ShouldBe(envelope);
    }

    [Fact]
    public async Task Empty_encrypted_file_is_left_for_recovery_and_can_be_replaced_before_retry()
    {
        // Arrange
        using var root = SecretsToolScenario.Unconfigured();
        const string file = "placeholder.age";
        const string destination = "new.age";
        root.Write(file, string.Empty);
        var repository = Engine(root.Root);
        var token = TestContext.Current.CancellationToken;

        // Act
        var refused = await repository.MoveFile(file, destination, token);

        // Assert
        refused.IsFailure.ShouldBeTrue();
        new FileInfo(Path.Join(root.Root, file)).Length.ShouldBe(0);
        File.Exists(Path.Join(root.Root, destination)).ShouldBeFalse();
        const string envelope = "-----BEGIN AGE ENCRYPTED FILE-----\nfixture";
        root.Write(file, envelope);
        var retried = await repository.MoveFile(file, destination, token);
        retried.IsSuccess.ShouldBeTrue();
        var moved = await root.Read(destination);
        moved.ShouldBe(envelope);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Malformed_or_oversized_sops_metadata_does_not_move_the_source(bool oversized)
    {
        // Arrange
        using var root = SecretsToolScenario.WithOneRecipient();
        const string source = "secrets/old.sops.json";
        const string target = "secrets/new.sops.json";
        root.Write(source, "{}");
        string path = Path.Join(root.Root, source);
        if (oversized)
        {
            using var stream = File.OpenWrite(path);
            stream.SetLength((16L * 1024 * 1024) + 1);
        }

        long size = new FileInfo(path).Length;

        // Act
        var moved = await Engine(root.Root).MoveFile(source, target, TestContext.Current.CancellationToken);

        // Assert
        moved.IsFailure.ShouldBeTrue();
        new FileInfo(path).Length.ShouldBe(size);
        File.Exists(Path.Join(root.Root, target)).ShouldBeFalse();
        File.Exists(path + ".moving").ShouldBeFalse();
    }

    [Fact]
    public async Task An_unreadable_policy_and_a_plaintext_age_candidate_stay_in_place()
    {
        // Arrange
        using var repository = SecretsToolScenario.Configured("invalid");
        const string source = "file.age";
        var engine = Engine(repository.Root);
        var token = TestContext.Current.CancellationToken;
        repository.Write(source, "age-encryption.org/v1\nfixture");

        // Act
        var invalidPolicy = await engine.MoveFile(source, "new.age", token);
        File.Delete(Path.Join(repository.Root, SecretsConfigurationFile.RelativePath));
        repository.Write(source, "fixture only");
        var invalidAge = await engine.MoveFile(source, "new.age", token);

        // Assert
        invalidPolicy.IsFailure.ShouldBeTrue();
        invalidAge.IsFailure.ShouldBeTrue();
        File.Exists(Path.Join(repository.Root, source)).ShouldBeTrue();
        File.Exists(Path.Join(repository.Root, "new.age")).ShouldBeFalse();
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.UnixFiles), Skip = RealPrograms.NoUnixFilesReason)]
    public async Task Symbolic_source_destination_and_directory_links_are_rejected()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        using var other = SecretsToolScenario.Unconfigured();
        const string ciphertext = "age-encryption.org/v1\nfixture";
        repository.Write("first.age", ciphertext);
        other.Write("external.age", ciphertext);
        File.CreateSymbolicLink(Path.Join(repository.Root, "alias.age"), Path.Join(other.Root, "external.age"));
        File.CreateSymbolicLink(Path.Join(repository.Root, "dangling.age"), Path.Join(other.Root, "absent.age"));
        Directory.CreateSymbolicLink(Path.Join(repository.Root, "linked"), other.Root);
        var engine = Engine(repository.Root);
        var token = TestContext.Current.CancellationToken;

        // Act
        var alias = await engine.MoveFile("alias.age", "new.age", token);
        var dangling = await engine.MoveFile("first.age", "dangling.age", token);
        var outside = await engine.MoveFile("first.age", "linked/new.age", token);

        // Assert
        alias.IsFailure.ShouldBeTrue();
        dangling.IsFailure.ShouldBeTrue();
        outside.IsFailure.ShouldBeTrue();
        string actual = await repository.Read("first.age");
        actual.ShouldBe(ciphertext);
        File.Exists(Path.Join(other.Root, "new.age")).ShouldBeFalse();
        new FileInfo(Path.Join(repository.Root, "dangling.age")).LinkTarget.ShouldNotBeNull();
    }

    [Theory(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.FifoAvailable), Skip = RealPrograms.FifoUnavailableReason)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_fifo_as_source_or_rule_file_returns_promptly_without_mutation(bool policy)
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        Directory.CreateDirectory(Path.Join(repository.Root, ".config"));
        string candidate = Path.Join(repository.Root, "first.age");
        if (policy)
        {
            repository.Write("first.age", "age-encryption.org/v1\nfixture");
        }

        string fifo = policy ? Path.Join(repository.Root, SecretsConfigurationFile.RelativePath) : candidate;
        var token = TestContext.Current.CancellationToken;
        using var made = await new SystemToolRunner().Run(new ToolRequest("/usr/bin/mkfifo", [fifo]), token);

        // Act
        var result = await Engine(repository.Root).MoveFile("first.age", "new.age", token).WaitAsync(TimeSpan.FromSeconds(5), token);

        // Assert
        made.ExitCode.ShouldBe(0);
        result.IsFailure.ShouldBeTrue();
        File.Exists(candidate).ShouldBeTrue();
        File.Exists(Path.Join(repository.Root, "new.age")).ShouldBeFalse();
        File.Exists(candidate + ".moving").ShouldBeFalse();
    }
}
