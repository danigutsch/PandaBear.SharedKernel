using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the size and encoding limits on every secret value, and what the command help promises.</summary>
public sealed class VaultwardenValueLimitTests
{
    private const int Limit = 65_536;

    [Fact]
    public async Task A_stored_value_that_is_not_utf8_is_refused_before_any_request()
    {
        using var f = new VaultwardenFixture();
        f.StoredBytes["app.sops.yaml#vault.alpha"] = [0xC3, 0x28];
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("is not UTF-8 text", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_value_of_exactly_the_limit_is_accepted_and_one_more_byte_is_refused()
    {
        using var f = new VaultwardenFixture();
        f.Stored["app.sops.yaml#vault.alpha"] = new string('a', Limit);
        (await f.Run("plan")).ExitCode.ShouldBe(0);
        f.Stored["app.sops.yaml#vault.alpha"] = new string('a', Limit + 1);
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(1, result.Output);
    }

    [Fact]
    public async Task A_password_variable_of_exactly_the_limit_is_accepted_and_one_more_character_is_refused()
    {
        using var f = new VaultwardenFixture();
        f.Variables["MASTER_REF"] = new string('p', Limit);
        (await f.Run("plan")).ExitCode.ShouldBe(0);
        f.Variables["MASTER_REF"] = new string('p', Limit + 1);
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("MASTER_REF is not set", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_site_option_is_a_usage_error_that_sends_nothing()
    {
        using var f = new VaultwardenFixture();
        var root = new RootCommand { VaultwardenCommandLine.Create() };
        var parsed = root.Parse(["vaultwarden", "sync", "plan"]);
        parsed.Errors.Count.ShouldBe(1);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("plan", "Report pending work. Sends only reads and the sign-in that proves the credential.")]
    [InlineData("apply", "Run the cryptographic self-test, register the account and create the organization only if declared, converge the collection, then read back and require a match.")]
    [InlineData("verify", "Compare the server with the declaration, sending only reads and the sign-in; exits 1 on drift.")]
    public async Task The_help_describes_each_verb_and_each_option(string verb, string description)
    {
        var root = new RootCommand { VaultwardenCommandLine.Create() };
        using var output = new InvariantStringWriter();
        await root.Parse(["vaultwarden", "sync", verb, "--help"]).InvokeAsync(new InvocationConfiguration { Output = output }, TestContext.Current.CancellationToken);
        var help = output.ToString();
        help.ShouldContain(description, StringComparison.Ordinal);
        help.ShouldContain("Private versioned vault declaration; secrets appear only as references.", StringComparison.Ordinal);
        help.ShouldContain("Directory that holds the encrypted files; defaults to the declaration's directory.", StringComparison.Ordinal);
        help.ShouldContain("Age identity file that decrypts the referenced values.", StringComparison.Ordinal);
        help.ShouldContain("Site inventory whose recipient policy is checked before any value is read.", StringComparison.Ordinal);
        help.ShouldContain("--site", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_parent_and_group_help_describe_themselves()
    {
        var root = new RootCommand { VaultwardenCommandLine.Create() };
        using var output = new InvariantStringWriter();
        await root.Parse(["vaultwarden", "--help"]).InvokeAsync(new InvocationConfiguration { Output = output }, TestContext.Current.CancellationToken);
        output.ToString().ShouldContain("Check a Vaultwarden deployment and keep its shared collection in step with a private versioned declaration.", StringComparison.Ordinal);
        output.ToString().ShouldContain("  smoke ", StringComparison.Ordinal);
        output.ToString().ShouldContain("  sync ", StringComparison.Ordinal);
        using var group = new InvariantStringWriter();
        await root.Parse(["vaultwarden", "sync", "--help"]).InvokeAsync(new InvocationConfiguration { Output = group }, TestContext.Current.CancellationToken);
        group.ToString().ShouldContain("Converge the declared items of one organization collection from the site's encrypted store. Nothing undeclared is deleted or changed.", StringComparison.Ordinal);
    }
}
