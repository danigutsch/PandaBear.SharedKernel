namespace SharedKernel.Sandbox.Tests.Unit;

/// <summary>Tests which Git settings need an accepted risk.</summary>
[Trait(TestTraitNames.CapabilityName, "Sandbox")]
public sealed class GitConfigurationPolicyTests
{
    private static readonly SettingsRiskFlags NoFlags = new(false, false, false);

    [Theory]
    [InlineData("core.hooksPath")]
    [InlineData("CORE.HOOKSPATH")]
    [InlineData("core.fsmonitor")]
    [InlineData("core.sshCommand")]
    [InlineData("core.pager")]
    [InlineData("core.editor")]
    [InlineData("core.askPass")]
    [InlineData("sequence.editor")]
    [InlineData("credential.helper")]
    [InlineData("credential.https://git.example.invalid.helper")]
    [InlineData("gpg.program")]
    [InlineData("gpg.ssh.program")]
    [InlineData("gpg.ssh.defaultKeyCommand")]
    [InlineData("alias.st")]
    [InlineData("filter.lfs.clean")]
    [InlineData("diff.image.command")]
    [InlineData("diff.image.textconv")]
    [InlineData("merge.custom.driver")]
    [InlineData("include.path")]
    [InlineData("includeIf.gitdir:~/code/.path")]
    [InlineData("url.https://git.example.invalid/.insteadOf")]
    [InlineData("protocol.ext.allow")]
    [InlineData("example.unknown")]
    [InlineData("commit.gpgSign", "false")]
    [InlineData("TAG.gpgsign", "off")]
    [InlineData("commit.gpgSign", "0")]
    [InlineData("tag.gpgSign", "")]
    [InlineData("commit.gpgSign", "value")]
    public void A_setting_that_is_not_known_to_be_harmless_needs_its_flag(string key, string value = "value")
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(key);
        var configuration = TestSettings.WithGit(key, value);
        var refused = () => DesiredSettings.Build(configuration, NoFlags, ["/home/example"], enforce: true);

        // Act
        var preview = DesiredSettings.Build(configuration, NoFlags, ["/home/example"], enforce: false);
        var accepted = DesiredSettings.Build(configuration, NoFlags with { GitConfiguration = true }, ["/home/example"], enforce: true);

        // Assert
        var exception = refused.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(key, StringComparison.Ordinal);
        exception.Message.ShouldContain("Pass --accept-risk-git-configuration", StringComparison.Ordinal);
        preview.RiskWarnings.ShouldHaveSingleItem().ShouldStartWith("would require --accept-risk-git-configuration", StringComparison.Ordinal);
        accepted.GitConfiguration[key].ShouldBe(value);
    }

    [Theory]
    [InlineData("user.name")]
    [InlineData("User.Email")]
    [InlineData("user.signingKey")]
    [InlineData("author.name")]
    [InlineData("committer.email")]
    [InlineData("gpg.format")]
    [InlineData("commit.gpgSign", "true")]
    [InlineData("tag.gpgsign", "Yes")]
    [InlineData("commit.gpgSign", "on")]
    [InlineData("tag.gpgSign", "1")]
    public void The_identity_and_signing_need_no_flag(string key, string value = "value")
    {
        // Act
        var desired = DesiredSettings.Build(TestSettings.WithGit(key, value), NoFlags, ["/home/example"], enforce: true);

        // Assert
        desired.RiskWarnings.ShouldBeEmpty();
        desired.GitConfiguration.ShouldHaveCount(1);
    }
}
