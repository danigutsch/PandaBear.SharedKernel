using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which groups <see cref="AccountDeclaration"/> accepts without an acknowledgement.</summary>
[Trait(TestTraitNames.CapabilityName, "Account")]
[SupportedOSPlatform("linux")]
public sealed class AccountGroupTests
{
    [Theory]
    [InlineData("root")]
    [InlineData("sudo")]
    [InlineData("wheel")]
    [InlineData("admin")]
    [InlineData("lxd")]
    [InlineData("incus")]
    [InlineData("incus-admin")]
    [InlineData("microk8s")]
    [InlineData("libvirt")]
    [InlineData("disk")]
    [InlineData("kmem")]
    [InlineData("shadow")]
    [InlineData("adm")]
    [InlineData("systemd-journal")]
    [InlineData("staff")]
    [InlineData("input")]
    [InlineData("libvirtd")]
    [InlineData("lpadmin")]
    [InlineData("crontab")]
    [InlineData("ssh_keys")]
    [InlineData("ssl-cert")]
    [InlineData("dockerroot")]
    [InlineData("tty")]
    [InlineData("uinput")]
    [InlineData("video")]
    [InlineData("audio")]
    [InlineData("scanner")]
    [InlineData("wireshark")]
    [InlineData("plugdev")]
    [InlineData("netdev")]
    [InlineData("systemd-network")]
    [InlineData("nopasswdlogin")]
    [InlineData("autologin")]
    [InlineData("vboxusers")]
    [InlineData("backup")]
    [InlineData("operator")]
    [InlineData("example-admins")]
    [InlineData("users")]
    [InlineData("games")]
    [InlineData("Render")]
    public void A_group_that_is_not_known_to_be_harmless_must_be_acknowledged(string group)
    {
        // Arrange
        Action refused = () => _ = IdleStep.Of(new AccountDeclaration(groups: [group]));
        Action other = () => _ = IdleStep.Of(new AccountDeclaration(groups: [group, "docker"], acknowledgedGroups: ["docker"]));

        // Act
        var first = refused.ShouldThrow<ArgumentException>();
        var second = other.ShouldThrow<ArgumentException>();
        var acknowledged = IdleStep.Of(new AccountDeclaration(groups: [group], acknowledgedGroups: [group]));

        // Assert
        first.Message.ShouldStartWith($"groups names {group}, which ", StringComparison.Ordinal);
        first.Message.ShouldContain("Name it in acknowledgedGroups, too.", StringComparison.Ordinal);
        second.Message.ShouldStartWith($"groups names {group}, which ", StringComparison.Ordinal);
        acknowledged.Name.ShouldBe("account");
    }

    [Theory]
    [InlineData("render")]
    [InlineData("kvm")]
    public void A_harmless_group_needs_no_acknowledgement(string group)
    {
        // Act
        var step = IdleStep.Of(new AccountDeclaration(groups: [group]));

        // Assert
        step.Name.ShouldBe("account");
    }

    [Fact]
    public void An_acknowledgement_of_a_group_that_is_not_declared_is_refused()
    {
        // Arrange
        Action create = static () => _ = IdleStep.Of(new AccountDeclaration(groups: ["render"], acknowledgedGroups: ["docker"]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("acknowledgedGroups[0] must be a group that groups names.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_plan_warns_about_a_group_whose_rights_are_not_known()
    {
        // Arrange
        using AccountScenario host = new();
        host.Groups["example-admins"] = "1500";

        // Act
        var plan = await StepRun.Plan(host.Step(groups: ["example-admins", "render"], acknowledged: ["example-admins"]));

        // Assert
        plan.Descriptions().ShouldBe(
            ["add example to the group example-admins, whose rights this command does not know", "add example to the group render"]);
    }
}
