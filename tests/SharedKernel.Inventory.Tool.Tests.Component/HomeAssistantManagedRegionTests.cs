namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the delivery owns only its region of configuration.yaml and refuses every merge that could cost the appliance what it already holds.</summary>
public sealed class HomeAssistantManagedRegionTests
{
    private static readonly HomeAssistantManagedRegion Region = new("# >>> begin", "# <<< end");
    private static readonly Dictionary<string, string> Files = new(StringComparer.Ordinal)
    {
        ["recorder.yaml"] = "recorder:\n  commit_interval: 5\n",
        ["logger.yaml"] = "\nlogger:\n  default: warning\n\n"
    };

    [Fact]
    public void The_region_is_appended_after_what_the_appliance_holds_and_the_second_pass_is_in_step()
    {
        // Act
        var updated = Region.Update(HomeAssistantConfigSetup.Stock, Files).ShouldNotBeNull();

        // Assert
        updated.ShouldStartWith(HomeAssistantConfigSetup.Stock.TrimEnd('\n'), StringComparison.Ordinal);
        updated.IndexOf("logger:", StringComparison.Ordinal).ShouldBeLessThan(updated.IndexOf("recorder:", StringComparison.Ordinal));
        updated.ShouldContain("# --- logger.yaml ---\nlogger:\n  default: warning\n\n# --- recorder.yaml ---\nrecorder:", StringComparison.Ordinal);
        Region.Update(updated, Files).ShouldBeNull();
    }

    [Fact]
    public void An_edit_inside_the_region_is_overwritten_and_what_follows_the_region_is_kept()
    {
        // Arrange
        var updated = Region.Update(HomeAssistantConfigSetup.Stock, Files)!;
        var edited = updated.Replace("commit_interval: 5", "commit_interval: 99", StringComparison.Ordinal) + "\nautomation: !include automations.yaml\n";

        // Act
        var restored = Region.Update(edited, Files).ShouldNotBeNull();

        // Assert
        restored.ShouldContain("commit_interval: 5", StringComparison.Ordinal);
        restored.ShouldNotContain("99", StringComparison.Ordinal);
        restored.ShouldContain("automation: !include automations.yaml", StringComparison.Ordinal);
        Region.Strip(restored).ShouldBe(HomeAssistantConfigSetup.Stock + "automation: !include automations.yaml\n");
    }

    [Fact]
    public void A_key_declared_outside_the_region_is_refused_by_name_and_nothing_is_taken_over()
    {
        // Arrange
        Action merge = () => Region.Update("default_config:\nrecorder:\n  purge_keep_days: 2\n", Files);

        // Act
        var error = merge.ShouldThrow<InvalidDataException>();

        // Assert
        error.Message.ShouldContain("`recorder:`", StringComparison.Ordinal);
        error.Message.ShouldNotContain("logger", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a:\n# >>> begin\nstuff\n")]
    [InlineData("a:\n# >>> begin\n# <<< end\n# >>> begin\n# <<< end\n")]
    [InlineData("a:\n# >>> begin\n# >>> begin\n# <<< end\n")]
    [InlineData("a:\n# >>> begin\n# <<< end\nb:\n# <<< end\n")]
    public void A_region_that_is_not_closed_exactly_once_is_refused_because_nothing_would_be_preserved(string text)
    {
        // Act
        Action merge = () => Region.Update(text, Files);

        // Assert
        merge.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public void A_file_without_the_region_is_returned_unchanged_by_strip_and_an_empty_region_is_still_a_region()
    {
        // Act, Assert
        Region.Strip("a:\n").ShouldBe("a:\n");
        var updated = Region.Update("a:\n", new Dictionary<string, string>(StringComparer.Ordinal)).ShouldNotBeNull();
        updated.ShouldContain("# >>> begin", StringComparison.Ordinal);
        Region.Strip(updated).ShouldBe("a:\n");
    }

    [Fact]
    public void The_stock_file_alone_is_the_whole_remainder_when_the_region_is_stripped_to_an_empty_tail()
    {
        // Arrange
        var text = "a:\n\n# >>> begin\nx\n# <<< end\n   \n";

        // Act, Assert
        Region.Strip(text).ShouldBe("a:\n");
    }
}
