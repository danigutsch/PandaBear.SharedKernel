using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the state file, the three pushed series and that a store which cannot be reached never fails the record.</summary>
public sealed class RecordRunTests
{
    [Fact]
    public async Task A_successful_run_writes_the_state_and_pushes_three_series_with_the_lane_label()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["push"]!.GetValue<string>().ShouldBe("pushed");
        var request = fixture.Store.Requests.ShouldHaveSingleItem();
        request.Url.ShouldBe("http://metrics.example.test:8428/api/v1/import/prometheus");
        request.ContentType.ShouldBe("text/plain");
        request.Body.ShouldBe("""
            homelab_apply_lane_last_run_timestamp_seconds{lane="truenas-apps"} 1800000000.25 1800000000250
            homelab_apply_lane_last_success_timestamp_seconds{lane="truenas-apps"} 1800000000.25 1800000000250
            homelab_apply_lane_exit_code{lane="truenas-apps"} 0 1800000000250

            """.ReplaceLineEndings("\n"));
        var entry = fixture.State()["lanes"]!["truenas-apps"]!;
        entry["rc"]!.GetValue<int>().ShouldBe(0);
        entry["last_run"]!.GetValue<double>().ShouldBe(1_800_000_000.25);
    }

    [Fact]
    public async Task A_failed_run_keeps_the_last_success_and_a_later_success_moves_it()
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        var run = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);
        run.ShouldNotLeakSecrets();
        fixture.Clock.Now = fixture.Clock.Now.AddSeconds(1000);

        // Act
        var failed = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "2"]);

        // Assert
        failed.ShouldNotLeakSecrets();
        failed.Exit.ShouldBe(0, failed.Error);
        var entry = fixture.State()["lanes"]!["truenas-apps"]!;
        entry["rc"]!.GetValue<int>().ShouldBe(2);
        entry["last_run"]!.GetValue<double>().ShouldBe(1_800_001_000.25);
        entry["last_success"]!.GetValue<double>().ShouldBe(1_800_000_000.25);
        fixture.Store.Requests[1].Body.ShouldContain("homelab_apply_lane_last_success_timestamp_seconds{lane=\"truenas-apps\"} 1800000000.25 1800001000250", StringComparison.Ordinal);

        fixture.Clock.Now = fixture.Clock.Now.AddSeconds(1000);
        var secondRun = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);
        secondRun.ShouldNotLeakSecrets();
        fixture.State()["lanes"]!["truenas-apps"]!["last_success"]!.GetValue<double>().ShouldBe(1_800_002_000.25);
    }

    [Fact]
    public async Task A_lane_that_never_succeeded_has_a_last_success_of_zero()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var run = await fixture.Run(["--lane", "new-lane", "--exit-code", "4"]);
        run.ShouldNotLeakSecrets();

        // Assert
        fixture.Store.Requests.ShouldHaveSingleItem().Body.ShouldContain("last_success_timestamp_seconds{lane=\"new-lane\"} 0 ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_lanes_in_the_state_are_kept()
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        var run = await fixture.Run(["--lane", "one", "--exit-code", "0"]);
        run.ShouldNotLeakSecrets();

        // Act
        var secondRun = await fixture.Run(["--lane", "two", "--exit-code", "1"]);
        secondRun.ShouldNotLeakSecrets();

        // Assert
        fixture.State()["lanes"]!.AsObject().Select(pair => pair.Key).ToArray().ShouldBe(["one", "two"]);
    }

    [Fact]
    public async Task A_store_that_cannot_be_reached_leaves_the_exit_code_zero_and_the_state_written()
    {
        // Arrange
        using var fixture = new RecordRunFixture { Store = { Fault = true } };

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        result.Report!["push"]!.GetValue<string>().ShouldBe("failed");
        result.Error.ShouldContain("NOTE: truenas-apps ran, but its record could not be pushed (the store could not be reached)", StringComparison.Ordinal);
        fixture.State()["lanes"]!["truenas-apps"]!["rc"]!.GetValue<int>().ShouldBe(0);
    }

    [Fact]
    public async Task A_store_that_refuses_the_body_is_reported_without_what_it_said_and_never_fails_the_record()
    {
        // Arrange
        using var fixture = new RecordRunFixture { Store = { Answer = HttpStatusCode.BadGateway } };

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "3"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        result.Error.ShouldContain("the store answered HTTP 502", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_does_not_answer_in_time_is_reported_and_never_fails_the_record()
    {
        // Arrange
        using var fixture = new RecordRunFixture { Deadline = TimeSpan.FromMilliseconds(100), Store = { Hang = true } };

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        result.Error.ShouldContain("did not answer in time", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_push_writes_the_state_only()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0", "--no-push"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["push"]!.GetValue<string>().ShouldBe("skipped");
        fixture.Store.Requests.ShouldBeEmpty();
        File.Exists(fixture.StatePath).ShouldBeTrue();
    }

    [Fact]
    public async Task The_state_is_sorted_indented_and_readable_only_by_its_owner()
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        var run = await fixture.Run(["--lane", "zeta", "--exit-code", "0"]);
        run.ShouldNotLeakSecrets();
        var secondRun = await fixture.Run(["--lane", "alpha", "--exit-code", "0"]);
        secondRun.ShouldNotLeakSecrets();

        // Act
        var text = await File.ReadAllTextAsync(fixture.StatePath, TestContext.Current.CancellationToken);

        // Assert
        text.IndexOf("alpha", StringComparison.Ordinal).ShouldBeLessThan(text.IndexOf("zeta", StringComparison.Ordinal));
        text.ShouldContain("\n  ", StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(fixture.StatePath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Directory.GetFiles(Path.GetDirectoryName(fixture.StatePath)!).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"lanes": 5}""")]
    [InlineData("[]")]
    public async Task A_corrupt_state_file_starts_a_fresh_record(string content)
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        Directory.CreateDirectory(Path.GetDirectoryName(fixture.StatePath)!);
        await File.WriteAllTextAsync(fixture.StatePath, content, TestContext.Current.CancellationToken);

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.State()["lanes"]!.AsObject().Select(pair => pair.Key).ToArray().ShouldBe(["truenas-apps"]);
    }

    [Fact]
    public async Task A_state_file_that_cannot_be_written_fails_the_record_and_pushes_nothing()
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        Directory.CreateDirectory(fixture.StatePath);

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutPushing(fixture, "state file cannot be written");
    }

    [Fact]
    public async Task A_state_directory_that_cannot_be_created_fails_the_record_and_pushes_nothing()
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        await File.WriteAllTextAsync(fixture.PathOf("state"), "a file", TestContext.Current.CancellationToken);

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutPushing(fixture);
    }

    [Theory]
    [InlineData("a\"b")]
    [InlineData("a b")]
    [InlineData("a\nb")]
    [InlineData("a}b")]
    [InlineData("-a")]
    [InlineData(".a")]
    [InlineData("")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901234x")]
    public async Task A_lane_that_could_break_out_of_a_label_is_refused_before_anything_is_written_or_sent(string lane)
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", lane, "--exit-code", "0"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeRecording(fixture, "nothing was recorded");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public async Task An_exit_code_outside_zero_to_255_is_refused_before_anything_is_written_or_sent(int code)
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", "truenas-apps", "--exit-code", code.ToString(System.Globalization.CultureInfo.InvariantCulture)]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeRecording(fixture);
    }

    [Fact]
    public async Task A_lane_derived_from_the_ansible_command_is_the_playbook()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--exit-code", "0", "--", "ansible-playbook", "-i", "inv.yml", "-e", "x=y", "ansible/playbooks/truenas-caddy-config.yml"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["lane"]!.GetValue<string>().ShouldBe("truenas-caddy-config");
        fixture.State()["lanes"]!.AsObject().Select(pair => pair.Key).ToArray().ShouldBe(["truenas-caddy-config"]);
    }

    [Theory]
    [InlineData("ansible-playbook", "play.yml", "--check")]
    [InlineData("ansible-playbook", "play.yml", "--syntax-check")]
    [InlineData("ansible-lint", "play.yml")]
    public async Task A_check_run_or_another_command_is_not_recorded(params string[] command)
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--exit-code", "0", "--", .. command]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["recorded"]!.GetValue<bool>().ShouldBeFalse();
        fixture.Store.Requests.ShouldBeEmpty();
        File.Exists(fixture.StatePath).ShouldBeFalse();
    }

    [Fact]
    public async Task A_lane_derived_from_the_command_is_validated_like_any_other()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--exit-code", "0", "--", "ansible-playbook", "a\"b.yml"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutPushing(fixture);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Either_a_lane_or_a_command_is_required_but_not_both(bool both)
    {
        // Arrange
        using var fixture = new RecordRunFixture();
        string[] arguments = both ? ["--lane", "x", "--exit-code", "0", "--", "ansible-playbook", "a.yml"] : ["--exit-code", "0"];

        // Act
        var result = await fixture.Run(arguments);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutPushing(fixture, "either --lane or");
    }

    [Theory]
    [InlineData("pushUrl: http://metrics.example.test:8428/api/v1/import/prometheus", "pushUrl: http://user:pw@metrics.example.test/x")]
    [InlineData("pushUrl: http://metrics.example.test:8428/api/v1/import/prometheus", "pushUrl: ftp://metrics.example.test/x")]
    [InlineData("pushUrl: http://metrics.example.test:8428/api/v1/import/prometheus", "pushUrl: http://metrics.example.test/x?token=1")]
    [InlineData("prefix: homelab_apply_lane", "prefix: 1bad")]
    [InlineData("prefix: homelab_apply_lane", "prefix: bad-name")]
    [InlineData("prefix: homelab_apply_lane", "prefix: bad{name")]
    [InlineData("version: 1", "version: 3")]
    public async Task A_malformed_declaration_is_refused_before_anything_is_written_or_sent(string original, string replacement)
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", "x", "--exit-code", "0"], RecordRunFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeRecording(fixture, "Invalid apply-record declaration");
    }

    [Fact]
    public async Task A_declaration_without_a_prefix_is_refused_and_nothing_is_sent_or_written()
    {
        // Arrange
        using var fixture = new RecordRunFixture();

        // Act
        var result = await fixture.Run(["--lane", "x", "--exit-code", "0"], RecordRunFixture.Declaration.Replace("prefix: homelab_apply_lane", "", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeRecording(fixture);
    }
}
