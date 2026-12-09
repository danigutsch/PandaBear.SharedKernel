using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an answer of the wrong shape fails the command without a write and without echoing what the appliance said.</summary>
public sealed class HomeAssistantMalformedAnswerTests
{
    private const string Private = "private upstream text";
    private const string Section = "restore:\n  agentId: backup.local";

    [Theory]
    [InlineData("null", 0)]
    [InlineData("""{"result":"private upstream text"}""", 0)]
    [InlineData("""{"result":5,"errors":"private upstream text"}""", 0)]
    [InlineData("""{"pad":"PAD"}""", 1_100_000)]
    public async Task A_check_answer_that_is_null_oversized_or_without_a_verdict_fails_and_is_not_echoed(string body, int padding)
    {
        ArgumentNullException.ThrowIfNull(body);
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        f.Appliance.Core.CheckBody = body.Replace("PAD", new string('x', padding), StringComparison.Ordinal);
        var result = await f.Run("config", "check", HomeAssistantConfigSetup.Declaration(f));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain(Private, StringComparison.Ordinal);
        f.Appliance.Core.RestartCalls.ShouldBe(0);
        f.Appliance.Core.Staged.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"backups":"private upstream text"}""")]
    [InlineData("""{"backups":{"private upstream text":1}}""")]
    public async Task A_listing_that_is_not_the_expected_shape_fails_and_deletes_nothing(string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "backup.local");
        f.Appliance.Core.Replace(info: JsonNode.Parse(reply));
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, "abc12345", "--remove-drill-copy");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain(Private, StringComparison.Ordinal);
        f.Appliance.Core.Backups.Keys.ToArray().ShouldBe(["abc12345"]);
    }

    [Fact]
    public async Task A_listing_without_backups_means_the_backup_is_not_listed()
    {
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Replace(info: new JsonObject());
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, "abc12345");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("not listed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_answers_a_list_fails_the_read_and_stages_nothing()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        f.Appliance.Core.Replace(store: new JsonArray(Private));
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain(Private, StringComparison.Ordinal);
        f.Appliance.Core.Staged.ShouldBeEmpty();
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"restart":"private upstream text"}""")]
    public async Task A_configure_answer_that_does_not_say_restart_is_not_a_restart_and_is_not_echoed(string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantConfigSetup.Files(f);
        f.Appliance.Core.Replace(configure: JsonNode.Parse(reply));
        var result = await f.Run("config", "apply", HomeAssistantConfigSetup.Declaration(f, ingress: false));
        result.Output.ShouldNotContain(Private, StringComparison.Ordinal);
        f.Appliance.Core.Staged.ShouldHaveSingleItem();
        f.Appliance.Core.RestartCalls.ShouldBe(0);
    }

    [Fact]
    public async Task An_upload_lost_on_the_way_reports_no_status_and_stores_nothing()
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantRestoreArchiveBuilder.Write(f.Scratch("restored"), "drill.tar");
        f.Appliance.Core.UploadLost = true;
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", f.Scratch("restored"));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("(status 0)", StringComparison.Ordinal);
        f.Appliance.Core.Backups.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"slug":"abc12345"}""", 0)]
    [InlineData("""{"slug":"abc12345","date":5}""", 0)]
    [InlineData("""{"slug":"abc12345","date":"DATE"}""", 65)]
    [InlineData("""{"slug":"abc12345","date":"a\u0007b"}""", 0)]
    public async Task An_archive_without_a_usable_date_is_reported_with_an_unknown_date(string raw, int length)
    {
        ArgumentNullException.ThrowIfNull(raw);
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantRestoreArchiveBuilder.Write(f.Scratch("restored"), "drill.tar", raw: raw.Replace("DATE", new string('9', length), StringComparison.Ordinal));
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", f.Scratch("restored"));
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("dated unknown", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, true, 0)]
    [InlineData("""{"slug":"abc12345","pad":"PAD"}""", false, 1_100_000)]
    [InlineData("""{"slug":{"a":1}}""", false, 0)]
    public async Task Metadata_that_is_empty_oversized_or_names_no_text_slug_is_refused_before_any_request(string? raw, bool directory, int padding)
    {
        using var f = new HomeAssistantApplianceFixture();
        await HomeAssistantRestoreArchiveBuilder.Write(f.Scratch("restored"), "drill.tar", raw: raw?.Replace("PAD", new string('x', padding), StringComparison.Ordinal), directoryMetadata: directory);
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", f.Scratch("restored"));
        result.ExitCode.ShouldBe(1);
        f.Appliance.Requests.ShouldBeEmpty();
        f.Appliance.Core.Uploads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(65, 1, 10)]
    [InlineData(2, 5, 10)]
    [InlineData(2, 1, 1030)]
    public async Task A_backup_target_beyond_its_bounds_is_refused(int nameLength, int serverLabels, int pathLength)
    {
        using var f = new HomeAssistantApplianceFixture();
        var target = $"backupTarget:\n  name: {new string('a', nameLength)}\n  server: {string.Join('.', Enumerable.Repeat(new string('a', 60), serverLabels))}\n  path: /{new string('a', pathLength)}";
        var result = await f.Run("backup-target", "plan", f.Declaration(null, null, target), false, "--live", f.Scratch("none.json"));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid Home Assistant site declaration.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_directory_name_beyond_its_bound_is_refused()
    {
        using var f = new HomeAssistantApplianceFixture();
        var result = await f.Run("config", "check", f.Declaration(null, null, "configuration:\n  directory: " + new string('d', 256)));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid Home Assistant site declaration.", StringComparison.Ordinal);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void Null_settings_are_carried_into_the_payload_and_a_six_address_matches_its_host_network()
    {
        var stable = JsonNode.Parse("""{"ssl_key":null,"server_port":8123}""")!.AsObject();
        var settings = JsonNode.Parse("""{"ssl_certificate":null}""")!.AsObject();
        HomeAssistantHttpStore.Payload(stable, settings).ToJsonString().ShouldBe("""{"ssl_key":null,"server_port":8123,"ssl_certificate":null}""");
        HomeAssistantHttpStore.InStep(JsonNode.Parse("""{"p":["2001:db8::1/128"]}""")!.AsObject(), JsonNode.Parse("""{"p":["2001:db8::1"]}""")!.AsObject()).ShouldBeTrue();
        HomeAssistantHttpStore.InStep(JsonNode.Parse("""{"o":{"a":1}}""")!.AsObject(), JsonNode.Parse("""{"o":{"a":1}}""")!.AsObject()).ShouldBeTrue();
        HomeAssistantHttpStore.InStep(JsonNode.Parse("""{"p":[5]}""")!.AsObject(), JsonNode.Parse("""{"p":[5]}""")!.AsObject()).ShouldBeTrue();
        HomeAssistantHttpStore.InStep(JsonNode.Parse("""{"p":["not an address"]}""")!.AsObject(), JsonNode.Parse("""{"p":["not an address"]}""")!.AsObject()).ShouldBeTrue();
    }
}
