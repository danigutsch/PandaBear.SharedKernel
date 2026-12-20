namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the pure helpers behind the image commands: names, durations and Compose interpolation.</summary>
public sealed class ImageNamesTests
{
    [Theory]
    [InlineData("python", "docker.io", "library/python")]
    [InlineData("valkey/valkey", "docker.io", "valkey/valkey")]
    [InlineData("docker.io/library/postgres", "docker.io", "library/postgres")]
    [InlineData("ghcr.io/team/app", "ghcr.io", "team/app")]
    [InlineData("localhost/app", "localhost", "app")]
    [InlineData("localhost:5000/team/app", "localhost:5000", "team/app")]
    public void A_name_without_a_registry_host_is_on_docker_hub_and_a_single_component_there_is_in_the_library(string repository, string host, string path)
    {
        // Act, Assert
        ImageName.Split(repository).ShouldBe((host, path));
    }

    [Theory]
    [InlineData("1.2.3", 1)]
    [InlineData("v1.0.0-alpine", 1)]
    [InlineData("-bad", 0)]
    [InlineData("a b", 0)]
    public void A_tag_must_follow_the_distribution_grammar(string tag, int valid)
    {
        // Act, Assert
        ImageName.IsValidTag(tag).ShouldBe(valid == 1);
    }

    [Theory]
    [InlineData("90s", 90)]
    [InlineData("2m", 120)]
    [InlineData("1m30s", 90)]
    [InlineData("1h", 3600)]
    [InlineData("1.5s", 1)]
    [InlineData("30", 30)]
    [InlineData("1500ms", 1)]
    public void A_compose_duration_is_read_in_whole_seconds(string text, int seconds)
    {
        // Act, Assert
        ComposeDuration.Seconds(text).ShouldBe(seconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("500ms")]
    [InlineData("abc30s")]
    [InlineData("30 s")]
    [InlineData("1d")]
    [InlineData("-5s")]
    [InlineData("99999999999")]
    public void Text_that_is_only_partly_a_duration_or_shorter_than_a_second_is_not_read(string text)
    {
        // Act, Assert
        ComposeDuration.Seconds(text).ShouldBeNull();
    }

    [Theory]
    [InlineData("${A}/x", "./x")]
    [InlineData("${MISSING}/x", "${MISSING}/x")]
    [InlineData("${A:-d}", ".")]
    [InlineData("${EMPTY:-d}", "d")]
    [InlineData("${EMPTY-d}", "")]
    [InlineData("${MISSING-d}", "d")]
    [InlineData("${A:?m}", ".")]
    [InlineData("${EMPTY:?m}", "${EMPTY:?m}")]
    [InlineData("${EMPTY?m}", "")]
    [InlineData("${MISSING?m}", "${MISSING?m}")]
    [InlineData("${A:+yes}", "yes")]
    [InlineData("${EMPTY:+yes}", "")]
    [InlineData("${EMPTY+yes}", "yes")]
    [InlineData("${MISSING+yes}", "")]
    public void Variables_are_resolved_with_the_compose_rules_against_the_documented_values_only(string text, string expected)
    {
        // Act, Assert
        ComposeInterpolation.Substitute(text, new Dictionary<string, string> { ["A"] = ".", ["EMPTY"] = string.Empty }).ShouldBe(expected);
    }

    [Theory]
    [InlineData("/srv/p/web", "/srv/p", true)]
    [InlineData("/srv/p//web/./x", "/srv/p/", true)]
    [InlineData("/srv/p", "/srv/p", false)]
    [InlineData("/srv/other", "/srv/p", false)]
    [InlineData("/srv/pp/web", "/srv/p", false)]
    [InlineData("/srv/p/../x", "/srv/p", false)]
    [InlineData("/srv/p/web", "srv/p", false)]
    [InlineData("web", "/srv/p", false)]
    public void An_absolute_path_is_under_the_data_root_only_when_strictly_below_it_without_parent_segments(string path, string root, bool under)
    {
        // Act, Assert
        ComposeInterpolation.IsUnderDataRoot(path, root).ShouldBe(under);
    }

    [Theory]
    [InlineData("${A:-x:y}/data:/data", "${A:-x:y}/data")]
    [InlineData("./a:/b:ro", "./a")]
    [InlineData("plain", "plain")]
    public void A_short_volume_is_split_at_the_first_colon_outside_a_variable_form(string mount, string source)
    {
        // Act, Assert
        ComposeInterpolation.VolumeSource(mount).ShouldBe(source);
    }

    [Theory]
    [InlineData("1500us", 0)]
    [InlineData("2000000us", 2)]
    [InlineData("2000000µs", 2)]
    [InlineData("2000000000ns", 2)]
    public void Sub_second_units_count_by_their_size(string text, int seconds)
    {
        // Act
        var parsed = ComposeDuration.Seconds(text) ?? 0;

        // Assert
        parsed.ShouldBe(seconds);
    }
}
