
namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves that every command of the tree gets the credentials options and that a refusal is reported without any value.</summary>
[Collection(CredentialEnvironmentGroup.Name)]
public sealed class CustodyActionTests
{
    private const string Map = "version: 1\ncredentials:\n  FIXTURE_TOKEN:\n    secret: secrets/app.sops.yaml#service.token\n  FIXTURE_NEXT:\n    secret: secrets/app.sops.yaml#service.next\n";

    [Fact]
    public async Task A_command_reads_its_credential_from_the_store_and_the_transcript_never_shows_it()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n  next: fixture-next\n");
        store.Write("credentials.yml", Map);

        // Act
        var (code, output, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity);

        // Assert
        code.ShouldBe(0);
        output.ShouldBe("present 15\n");
        var transcript = output + error;

        transcript.ShouldNotContain("fixture-current", StringComparison.Ordinal);
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("secrets/app.sops.yaml#service.token");
    }

    [Fact]
    public async Task Without_the_option_the_command_reads_the_environment()
    {
        // Arrange
        using var store = new CustodyStore();
        using var variable = new ScopedEnvironmentVariable("FIXTURE_TOKEN", "fixture-operator");

        // Act
        var (code, output, _) = await CustodyProbe.Run(store);

        // Assert
        code.ShouldBe(0);
        output.ShouldBe("present 16\n");
        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refusal_is_reported_as_a_refusal_without_a_value_or_a_path()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", FakeSopsTool.Unreadable + "\n");
        store.Write("credentials.yml", Map);

        // Act
        var (code, output, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity);

        // Assert
        code.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldBe("REFUSING: Credential FIXTURE_TOKEN: An encrypted file exists but cannot be decrypted with the supplied identity.\n");
        error.ShouldNotContain(store.Root, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 9\n")]
    [InlineData("not: [valid\n")]
    public async Task An_invalid_credentials_document_stops_the_command_before_it_runs(string document)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("credentials.yml", document);

        // Act
        var (code, output, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"));

        // Assert
        code.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldBe("The credentials document cannot be read or is invalid.\n");
    }

    [Fact]
    public async Task A_missing_credentials_document_stops_the_command_before_it_runs()
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        var (code, _, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "absent.yml"));

        // Assert
        code.ShouldBe(2);
        error.ShouldBe("The credentials document cannot be read or is invalid.\n");
    }

    [Fact]
    public async Task A_relative_identity_is_refused_before_the_command_runs()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("credentials.yml", Map);

        // Act
        var (code, _, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", "identity.txt");

        // Assert
        code.ShouldBe(2);
        error.ShouldBe("The credentials identity must be the absolute path of an age identity file.\n");
    }

    [Fact]
    public async Task A_synchronous_command_runs_inside_the_wrapper_and_keeps_its_exit_code()
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        var code = await CustodyProbe.RunSynchronous(store);

        // Assert
        code.ShouldBe(7);
    }

    [Fact]
    public void A_refusal_has_the_usual_constructors()
    {
        // Act, Assert
        new CustodyRefusalException().Message.ShouldNotBeNull();
        new CustodyRefusalException("text").Message.ShouldBe("text");
        new CustodyRefusalException("text", new InvalidOperationException("cause")).InnerException!.Message.ShouldBe("cause");
    }

    [Fact]
    public async Task A_policy_that_cannot_be_loaded_stops_the_command_before_anything_is_decrypted()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        store.Write("credentials.yml", "version: 1\npolicy: missing-site.yml\ncredentials:\n  FIXTURE_TOKEN:\n    secret: secrets/app.sops.yaml#service.token\n");

        // Act
        var (code, output, error) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity);

        // Assert
        code.ShouldBe(2);
        output.ShouldBeEmpty();
        error.ShouldBe("REFUSING: The site declaration named by the credentials document cannot be read or is invalid.\n");
        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_credentials_document_without_an_identity_still_runs_commands_that_need_no_decryption()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("credentials.yml", "version: 1\n");

        // Act
        var (code, _, _) = await CustodyProbe.Run(store, "--credentials", Path.Join(store.Root, "credentials.yml"));

        // Assert
        code.ShouldBe(0);
        store.Sops.Asked.ShouldBeEmpty();
    }
}
