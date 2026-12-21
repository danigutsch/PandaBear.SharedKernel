using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the operator verdicts, the order of checks and the unused credential and transport of the protected site verification.</summary>
public sealed class ProtectedSiteVerdictTests
{
    [Fact]
    public async Task An_undeclared_service_is_named_exactly_before_any_credential_is_read()
    {
        // Arrange
        using var run = new ProtectedSiteRun("missing");

        // Act
        var result = await run.Invoke();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("Select a declared service of this type.\n");
        result.Output.ShouldBe(string.Empty);
        run.Reads.ShouldBe(0);
        run.Requests.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_site_file_reads_no_credential_and_sends_no_request()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity", copySite: false);

        // Act
        var result = await run.Invoke();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("The site file cannot be read as UTF-8.\n");
        result.Output.ShouldBe(string.Empty);
        run.Reads.ShouldBe(0);
        run.Requests.ShouldBe(0);
    }

    [Fact]
    public async Task A_recipient_policy_failure_reads_no_credential_and_sends_no_request()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity", copyPolicy: false);

        // Act
        var result = await run.Invoke();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("secrets[0].path: The referenced encrypted file is missing.\n");
        result.Output.ShouldBe(string.Empty);
        run.Reads.ShouldBe(0);
        run.Requests.ShouldBe(0);
    }

    [Fact]
    public async Task An_unreadable_credential_is_reported_without_any_request()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity", credential: Result.Error<SecretBytes>("No identity."));

        // Act
        var result = await run.Invoke();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("No identity.\n");
        result.Output.ShouldBe(string.Empty);
        run.Reads.ShouldBe(1);
        run.Requests.ShouldBe(0);
    }

    [Fact]
    public async Task A_refused_operator_prints_nothing_on_the_output_stream()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity", refuse: true);

        // Act
        var result = await run.Invoke();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_verified_site_prints_exactly_the_success_line_and_nothing_on_the_error_stream()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity");

        // Act
        var result = await run.Invoke();

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Operator identity, issuer discovery and authorization-code clients verified.\n");
        result.Error.ShouldBe(string.Empty);
        run.Reads.ShouldBe(1);
    }

    [Theory]
    [InlineData("--site")]
    [InlineData("--service")]
    [InlineData("--age-identity")]
    public async Task Every_option_is_required(string omitted)
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity");

        // Act
        var result = await run.Invoke(omitted);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain(omitted, StringComparison.Ordinal);
        run.Reads.ShouldBe(0);
    }

    [Fact]
    public async Task Help_describes_the_command_and_every_option()
    {
        // Arrange
        using var run = new ProtectedSiteRun("identity");

        // Act
        var result = await run.Invoke(help: true);

        // Assert
        result.Output.ShouldContain("Verify the operator's token, discovery and the declared authorization-code clients.", StringComparison.Ordinal);
        result.Output.ShouldContain("Path to the versioned site YAML.", StringComparison.Ordinal);
        result.Output.ShouldContain("Selected service ID.", StringComparison.Ordinal);
        result.Output.ShouldContain("Age identity file for the protected operator readback.", StringComparison.Ordinal);
    }
}
