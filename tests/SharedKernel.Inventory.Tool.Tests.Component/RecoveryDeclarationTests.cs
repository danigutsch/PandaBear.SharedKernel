using System.Net;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each declared field is required, each optional field is accepted, and each invalid value is refused by name before a credential is read or a request is made.</summary>
public sealed partial class RecoveryDeclarationTests
{
    [Theory]
    [InlineData("authentik", "username")]
    [InlineData("authentik", "passwordRef")]
    [InlineData("authentik", "totpSecretRef")]
    [InlineData("authentik", "slug")]
    [InlineData("authentik", "clientId")]
    [InlineData("authentik", "clientSecretRef")]
    [InlineData("authentik", "redirectUri")]
    [InlineData("vaultwarden", "email")]
    [InlineData("vaultwarden", "userId")]
    [InlineData("vaultwarden", "apiKeyRef")]
    [InlineData("vaultwarden", "cipherId")]
    [InlineData("vaultwarden", "id")]
    [InlineData("vaultwarden", "sha256")]
    public async Task A_missing_required_field_is_refused_before_anything_is_read_or_requested(string service, string key)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var f = new RecoveryFixture();

        // Act
        var declaration = Regex.Replace(RecoveryFixture.Declaration, $@"^\s+{key}: .*\n?", string.Empty, RegexOptions.Multiline | RegexOptions.NonBacktracking);

        // Assert
        declaration.ShouldNotBe(RecoveryFixture.Declaration);
        var result = await f.Run(service, declaration);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldStartWith("Invalid recovery declaration: ", StringComparison.Ordinal);
        (f.SecretReads, f.Transports).ShouldBe((0, 0));
    }

    [Theory]
    [InlineData("authentik")]
    [InlineData("vaultwarden")]
    public async Task A_missing_server_or_application_block_is_refused(string service)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(service);
        using var f = new RecoveryFixture();

        // Act
        var declaration = RecoveryFixture.Declaration.Replace(service == "authentik" ? "server: https://auth.test\n" : "server: https://vault.test\n", string.Empty, StringComparison.Ordinal);
        var smokeRun = await f.Run(service, declaration);

        // Assert
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.Output.ShouldStartWith("Invalid recovery declaration: ", StringComparison.Ordinal);
        var noApplication = Regex.Replace(RecoveryFixture.Declaration, @"^  application:\n(    .*\n)+", string.Empty, RegexOptions.Multiline | RegexOptions.NonBacktracking);
        var authentikRun = await f.Run("authentik", noApplication);
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.ShouldStartWith("Invalid recovery declaration: ", StringComparison.Ordinal);
        var noAttachment = Regex.Replace(RecoveryFixture.Declaration, @"^  attachment:\n(    .*\n?)+", string.Empty, RegexOptions.Multiline | RegexOptions.NonBacktracking);
        var vaultwardenRun = await f.Run("vaultwarden", noAttachment);
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.Output.ShouldStartWith("Invalid recovery declaration: ", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task The_optional_address_and_forward_authentication_fields_are_accepted_for_both_services_and_pin_the_address()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var declaration = RecoveryFixture.Declaration.Replace("server: https://auth.test", "server: https://auth.test\n  address: 192.0.2.8", StringComparison.Ordinal).Replace("server: https://vault.test", "server: https://vault.test\n  address: 2001:db8::9", StringComparison.Ordinal);
        var authentikRun = await f.Run("authentik", declaration);

        // Assert
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.ExitCode.ShouldBe(0);
        var vaultwardenRun = await f.Run("vaultwarden", declaration);
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.ExitCode.ShouldBe(0);
        f.Pins.ShouldBe([IPAddress.Parse("192.0.2.8"), IPAddress.Parse("2001:db8::9")]);
        var without = Regex.Replace(RecoveryFixture.Declaration, @"^  forwardAuth: .*\n", string.Empty, RegexOptions.Multiline | RegexOptions.NonBacktracking);
        using var plain = new RecoveryFixture();
        var result = await plain.Run("authentik", without);
        result.ShouldNotLeakSecrets();
        result.Output.ShouldNotContain("forward authentication", StringComparison.Ordinal);
        plain.Authentik.Requests.ShouldNotContain(static request => request.Path == "/outpost.goauthentik.io/auth/caddy");
    }

    [Theory]
    [InlineData("authentik", "address: 0.0.0.0", "address must be a literal IPv4 or IPv6 address.")]
    [InlineData("authentik", "username: te!ster", "username is invalid.")]
    [InlineData("authentik", "redirectUri: http://app.test/callback", "application.redirectUri must be the exact https callback, without credentials, query or fragment.")]
    [InlineData("authentik", "redirectUri: https://app.test/callback?x=1", "application.redirectUri must be the exact https callback, without credentials, query or fragment.")]
    [InlineData("authentik", "slug: Not A Slug", "application.slug")]
    [InlineData("authentik", "clientId: Not A Client", "application.clientId")]
    [InlineData("vaultwarden", "email: nobody", "email is invalid.")]
    [InlineData("vaultwarden", "cipherId: 22222222-2222-4222-8222-22222222222X", "cipherId must be a lower-case UUID.")]
    [InlineData("vaultwarden", "userId: 11111111-1111-4111-8111-11111111111G", "userId must be a lower-case UUID.")]
    [InlineData("vaultwarden", "id: Not An Id", "attachment.id")]
    public async Task An_invalid_value_is_refused_by_name_before_anything_is_read_or_requested(string service, string replacement, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(replacement);
        using var f = new RecoveryFixture();
        var key = replacement[..replacement.IndexOf(':', StringComparison.Ordinal)];
        var declaration = key == "address"
            ? RecoveryFixture.Declaration.Replace("server: https://auth.test", "server: https://auth.test\n  address: 0.0.0.0", StringComparison.Ordinal)
            : Regex.Replace(RecoveryFixture.Declaration, $@"^(\s+){key}: .*$", $"$1{replacement}", RegexOptions.Multiline | RegexOptions.NonBacktracking);

        // Act
        var result = await f.Run(service, declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedReporting("Invalid recovery declaration: " + message);
        (f.SecretReads, f.Transports).ShouldBe((0, 0));
    }

    [Theory]
    [InlineData("cipherId", "22222222222242228222222222222222")]
    [InlineData("cipherId", "{22222222-2222-4222-8222-222222222222}")]
    [InlineData("userId", "11111111-1111-4111-8111-11111111111A")]
    public async Task A_value_that_is_not_a_lower_case_hyphenated_identifier_is_refused(string key, string value)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        using var f = new RecoveryFixture();

        // Act
        var declaration = Regex.Replace(RecoveryFixture.Declaration, $@"^(\s+){key}: .*$", $"$1{key}: '{value}'", RegexOptions.Multiline | RegexOptions.NonBacktracking);
        var vaultwardenRun = await f.Run("vaultwarden", declaration);

        // Assert
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.Output.Trim().ShouldBe($"Invalid recovery declaration: {key} must be a lower-case UUID.");
    }

    [Fact]
    public async Task A_missing_declaration_is_named_without_its_reason_and_no_section_message_follows()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var result = await f.Run("authentik", missing: true, timeout: null);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe("Invalid recovery declaration.");
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_service_without_a_section_says_which_one_is_missing()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var onlyVault = RecoveryFixture.Declaration[..RecoveryFixture.Declaration.IndexOf("authentik:", StringComparison.Ordinal)] + RecoveryFixture.Declaration[RecoveryFixture.Declaration.IndexOf("vaultwarden:", StringComparison.Ordinal)..];
        var authentikRun = await f.Run("authentik", onlyVault);

        // Assert
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.Trim().ShouldBe("The declaration has no authentik section.");
        var onlyAuthentik = RecoveryFixture.Declaration[..RecoveryFixture.Declaration.IndexOf("vaultwarden:", StringComparison.Ordinal)];
        var vaultwardenRun = await f.Run("vaultwarden", onlyAuthentik);
        vaultwardenRun.ShouldNotLeakSecrets();
        vaultwardenRun.Output.Trim().ShouldBe("The declaration has no vaultwarden section.");
    }

    [Fact]
    public async Task The_service_option_is_required_and_limited_to_the_two_services_and_the_timeout_defaults_to_a_usable_value()
    {
        // Arrange
        using var f = new RecoveryFixture();

        // Act
        var absent = await f.Run(null, timeout: null);

        // Assert
        absent.ShouldNotLeakSecrets();
        absent.ExitCode.ShouldNotBe(0);
        absent.Output.ShouldContain("Option '--service' is required.", StringComparison.Ordinal);
        var unknown = await f.Run("opencloud");
        unknown.ShouldNotLeakSecrets();
        unknown.ExitCode.ShouldNotBe(0);
        unknown.Output.ShouldContain("Argument 'opencloud' not recognized. Must be one of:", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
        using var none = new RecoveryFixture();
        var authentikRun = await none.Run("authentik", missing: true, timeout: null);
        authentikRun.ShouldNotLeakSecrets();
        authentikRun.Output.Trim().ShouldBe("Invalid recovery declaration.");
        var secondAuthentikRun = await f.Run("authentik", timeout: "0");
        secondAuthentikRun.ShouldNotLeakSecrets();
        secondAuthentikRun.Output.Trim().ShouldBe("Supply a finite per-request timeout inside the supported timer range.");
    }

    [Fact]
    public async Task The_help_describes_the_command_and_each_option()
    {
        // Arrange
        var root = new System.CommandLine.RootCommand { RecoveryCommandLine.Create() };
        using var verify = new InvariantStringWriter();

        // Act
        await root.Parse(["recovery", "verify", "--help"]).InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = verify }, TestContext.Current.CancellationToken);

        // Assert
        foreach (var text in new[] { "Private versioned declaration of the existing test identities and data that are read.", "The recovered service to read: authentik or vaultwarden. OpenCloud is read by 'opencloud restore verify'.",
            "Deadline in seconds for each request.", "Read the declared test identity and data through the recovered service. Provisions nothing; exits 1 when a check failed and 2 when one could not be proven." })
        {
            verify.ToString().ShouldContain(text, StringComparison.Ordinal);
        }

        using var top = new InvariantStringWriter();
        await root.Parse(["recovery", "--help"]).InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = top }, TestContext.Current.CancellationToken);
        top.ToString().ShouldContain("Read existing test identities and data through recovered services.", StringComparison.Ordinal);
    }
}
