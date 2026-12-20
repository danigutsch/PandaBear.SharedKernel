namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the lane of an ansible command is found: arguments are matched one by one, never as a flattened line.</summary>
public sealed class RecordRunLaneTests
{
    [Theory]
    [InlineData("truenas-caddy-config", "ansible-playbook", "-i", "inv.yml", "ansible/playbooks/truenas-caddy-config.yml")]
    [InlineData("play", "ansible-playbook", "play.yaml")]
    [InlineData("play", "ansible-playbook", "play.yml", "other.yml")]
    [InlineData("play", "ansible-playbook", "--vault-password-file=x.yml", "play.yml")]
    [InlineData("play", "ansible-playbook", "-l", "host", "-t", "tag", "--tags", "t", "--limit", "l", "--inventory", "i.yml", "play.yml")]
    public void The_lane_is_the_stem_of_the_first_playbook(string expected, params string[] command)
    {
        // Act, Assert
        RecordRunLane.Of(command).ShouldBe(expected);
    }

    [Theory]
    [InlineData("--check")]
    [InlineData("-C")]
    [InlineData("--syntax-check")]
    [InlineData("--list-tasks")]
    [InlineData("--list-hosts")]
    public void A_command_that_applies_nothing_has_no_lane(string flag)
    {
        // Act, Assert
        RecordRunLane.Of(["ansible-playbook", "play.yml", flag]).ShouldBeNull();
    }

    [Fact]
    public void An_extra_variable_whose_value_names_a_check_flag_does_not_silence_a_live_apply()
    {
        // Act, Assert
        RecordRunLane.Of(["ansible-playbook", "-e", "--check", "play.yml"]).ShouldBe("play");
        RecordRunLane.Of(["ansible-playbook", "--extra-vars", "-C", "play.yml"]).ShouldBe("play");
    }

    [Theory]
    [InlineData("ansible-lint", "play.yml")]
    [InlineData("python3", "play.yml")]
    public void Another_program_has_no_lane(params string[] command)
    {
        // Act, Assert
        RecordRunLane.Of(command).ShouldBeNull();
    }

    [Fact]
    public void An_empty_command_or_one_without_a_playbook_has_no_lane()
    {
        // Act, Assert
        RecordRunLane.Of([]).ShouldBeNull();
        RecordRunLane.Of(["ansible-playbook"]).ShouldBeNull();
        RecordRunLane.Of(["ansible-playbook", "--inventory", "inv.yml"]).ShouldBeNull();
        RecordRunLane.Of(["ansible-playbook", "--play.yml"]).ShouldBeNull();
    }

    [Theory]
    [InlineData("a")]
    [InlineData("truenas-apps")]
    [InlineData("a_b.c-d")]
    [InlineData("0lane")]
    public void A_plain_lane_is_valid(string lane)
    {
        // Act, Assert
        RecordRunLane.Valid(lane).ShouldBeTrue();
    }
}
