using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Age.Tests.Unit;

/// <summary>Tests the age adapter with a fake process runner.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ProcessAgeToolTests
{
    private const string Age = ProcessAgeToolScenario.AgeProgram;
    private const string Keygen = ProcessAgeToolScenario.KeygenProgram;

    [Fact]
    public async Task Encrypt_sends_recipients_as_arguments_and_the_plaintext_only_on_standard_input()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding("-----BEGIN AGE ENCRYPTED FILE-----\nAAAA\n-----END AGE ENCRYPTED FILE-----\n");
        const string plaintext = "very-secret-plaintext";

        // Act
        var armoredResult = await age.Tool.Encrypt(TestRecipients.Set(TestRecipients.First, TestRecipients.Second), Encoding.UTF8.GetBytes(plaintext), TestContext.Current.CancellationToken);
        var armored = armoredResult.ShouldBeSuccess();

        // Assert
        armored.ShouldStartWith("-----BEGIN AGE ENCRYPTED FILE-----", StringComparison.Ordinal);
        var request = age.Runner.ShouldHaveRunOnce(Age, "--encrypt", "--armor", "-r", TestRecipients.Second, "-r", TestRecipients.First);
        request.Arguments.ShouldNotContain(plaintext);
        Encoding.UTF8.GetString(age.Runner.Inputs.ShouldHaveSingleItem()).ShouldBe(plaintext);
    }

    [Fact]
    public async Task ReadRecipient_derives_the_public_recipient_and_leaves_the_callers_bytes()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding(TestRecipients.First + "\n");
        var identity = "AGE-SECRET-KEY-1EXAMPLE\n"u8.ToArray();

        // Act
        var recipient = await age.Tool.ReadRecipient(identity, TestContext.Current.CancellationToken);

        // Assert
        recipient.ShouldBeSuccess().Value.ShouldBe(TestRecipients.First);
        age.Runner.ShouldHaveRunOnce(Keygen, "-y");
        age.Runner.Inputs.ShouldHaveSingleItem().ShouldBe("AGE-SECRET-KEY-1EXAMPLE\n"u8.ToArray());
        identity.ShouldBe("AGE-SECRET-KEY-1EXAMPLE\n"u8.ToArray());
    }

    [Fact]
    public async Task Decrypt_passes_the_identity_file_path_and_the_ciphertext_on_standard_input()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding("the plaintext");
        var identity = AgeIdentityRef.Create("/keys/id.txt").ShouldBeSuccess();

        // Act
        var plaintextResult = await age.Tool.Decrypt(identity, "ciphertext"u8.ToArray(), TestContext.Current.CancellationToken);
        using var plaintext = plaintextResult.ShouldBeSuccess();

        // Assert
        plaintext.RevealUtf8().ShouldBe("the plaintext");
        age.Runner.ShouldHaveRunOnce(Age, "--decrypt", "-i", "/keys/id.txt");
        age.Runner.Inputs.ShouldHaveSingleItem().ShouldBe("ciphertext"u8.ToArray());
    }

    [Fact]
    public async Task A_failed_decrypt_reports_the_first_error_line_and_no_output()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Failing(1, "age: error: no identity matched any of the recipients\nage: report at https://example\n");

        // Act
        var result = await age.Tool.Decrypt(AgeIdentityRef.Create("/keys/id.txt").ShouldBeSuccess(), "x"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFailWithDetail("age exited with code 1: age: error: no identity matched any of the recipients");
    }

    [Fact]
    public async Task An_error_line_is_cleaned_of_control_characters_and_capped()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Failing(1, "bad\u001b[31m" + new string('x', 500));

        // Act
        var result = await age.Tool.Encrypt(TestRecipients.Set(TestRecipients.First), default, TestContext.Current.CancellationToken);

        // Assert
        var detail = result.ErrorDetails.ShouldNotBeNull().Detail;
        detail.ShouldNotContain("\u001b", StringComparison.Ordinal);
        detail.Length.ShouldBeLessThan(260);
    }

    [Fact]
    public async Task A_process_that_cannot_run_is_an_error_result_not_an_exception()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Throwing(new TimeoutException("The process did not finish within its time limit."));

        // Act
        var result = await age.Tool.Encrypt(TestRecipients.Set(TestRecipients.First), default, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFailWithDetail("age could not run: The process did not finish within its time limit.");
    }

    [Fact]
    public async Task GenerateIdentity_runs_age_keygen_with_an_output_path_and_returns_only_the_public_recipient()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding(string.Empty, $"Public key: {TestRecipients.First}\n");

        // Act
        var recipientResult = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);
        var recipient = recipientResult.ShouldBeSuccess();

        // Assert
        recipient.Value.ShouldBe(TestRecipients.First);
        age.Runner.ShouldHaveRunOnce(Keygen, "-o", age.IdentityPath);
    }

    [Fact]
    public async Task GenerateIdentity_reads_the_public_key_from_standard_output_too()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding($"# comment\nPublic key: {TestRecipients.Second}\n");

        // Act
        var recipientResult = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);
        var recipient = recipientResult.ShouldBeSuccess();

        // Assert
        recipient.Value.ShouldBe(TestRecipients.Second);
    }

    [Fact]
    public async Task GenerateIdentity_never_overwrites_an_existing_file_and_runs_nothing()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding();
        await File.WriteAllTextAsync(age.IdentityPath, "existing", TestContext.Current.CancellationToken);

        // Act
        var result = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        age.Runner.Requests.ShouldBeEmpty();
        var content = await File.ReadAllTextAsync(age.IdentityPath, TestContext.Current.CancellationToken);
        content.ShouldBe("existing");
    }

    [Fact]
    public async Task GenerateIdentity_needs_an_existing_directory()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding();

        // Act
        var result = await age.Tool.GenerateIdentity(AgeIdentityRef.Create("/nonexistent-directory-for-test/id.txt").ShouldBeSuccess(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        age.Runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("no key here\n")]
    [InlineData("Public key: not-a-recipient\n")]
    public async Task GenerateIdentity_fails_when_no_valid_public_key_is_printed(string output)
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding(string.Empty, output);

        // Act
        var result = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task GenerateIdentity_fails_when_the_file_is_left_readable_by_others()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.KeygenLeavingTheFileReadableByOthers();

        // Act
        var result = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("readable by others", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_keygen_is_an_error_result()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Failing(1, "age-keygen: error: failed");

        // Act
        var result = await age.Tool.GenerateIdentity(age.IdentityFile, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFailWithDetail("age-keygen exited with code 1: age-keygen: error: failed");
    }

    [Fact]
    public void The_adapter_requires_absolute_tool_paths_and_arguments()
    {
        // Act
        Action relative = () => _ = new ProcessAgeTool(FakeToolRunner.Succeeding(), "age", Keygen);
        Action relativeKeygen = () => _ = new ProcessAgeTool(FakeToolRunner.Succeeding(), Age, "age-keygen");
        Action noRunner = () => _ = new ProcessAgeTool(null!, Age, Keygen);
        Action noAge = () => _ = new ProcessAgeTool(FakeToolRunner.Succeeding(), null!, Keygen);
        Action noKeygen = () => _ = new ProcessAgeTool(FakeToolRunner.Succeeding(), Age, null!);

        // Assert
        relative.ShouldThrow<ArgumentException>();
        relativeKeygen.ShouldThrow<ArgumentException>();
        noRunner.ShouldThrow<ArgumentNullException>();
        noAge.ShouldThrow<ArgumentNullException>();
        noKeygen.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public async Task Null_arguments_are_refused()
    {
        // Arrange
        using var age = ProcessAgeToolScenario.Succeeding();

        // Act
        Func<Task> noDestination = async () => await age.Tool.GenerateIdentity(null!, TestContext.Current.CancellationToken);
        Func<Task> noRecipients = async () => await age.Tool.Encrypt(null!, default, TestContext.Current.CancellationToken);
        Func<Task> noIdentity = async () => await age.Tool.Decrypt(null!, default, TestContext.Current.CancellationToken);

        // Assert
        await noDestination.ShouldThrow<ArgumentNullException>();
        await noRecipients.ShouldThrow<ArgumentNullException>();
        await noIdentity.ShouldThrow<ArgumentNullException>();
    }
}
