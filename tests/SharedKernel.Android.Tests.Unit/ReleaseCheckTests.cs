using System.Net;
using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests how releases are compared with pins.</summary>
[Trait(TestTraitNames.CapabilityName, "ReleaseCheck")]
public sealed class ReleaseCheckTests : IDisposable
{
    private const string Good = """{"tag_name":"v2","name":"App 2","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"},{"name":"notes.txt"}]}""";
    private const string Older = """{"tag_name":"v1","name":"App 1","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""";
    private const string Draft = """{"tag_name":"v9","name":"App 9","draft":true,"prerelease":false,"assets":[{"name":"evil.apk"}]}""";
    private const string Beta = """{"tag_name":"v3-beta","name":"App 3","draft":false,"prerelease":true,"assets":[{"name":"app-arm64.apk"}]}""";
    private const string Empty = """{"tag_name":"v4","name":"App 4","draft":false,"prerelease":false,"assets":[]}""";
    private const string FDroid = """{ "name": "PRIVATE store", "source": "https://f-droid.org/en/packages/org.example.app/" }""";

    private readonly ReleaseScenario _scenario = new();

    [Fact]
    public async Task A_matching_recorded_list_proves_the_pin_without_a_network()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Draft},{Beta},{Empty},{Good},{Older}"));

        // Assert
        result.ShouldBe(new ReleaseCheckResult(1, 0, 0, 0, 0, 0, usedNetwork: false));
        result.ProvedAnything.ShouldBeTrue();
        _scenario.Output.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Older, "the selected tags differ from the expected tags")]
    [InlineData(Empty, "no eligible release has a matching APK")]
    [InlineData("""{"tag_name":"evil","name":"App","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""", "a selected tag is outside its pin")]
    [InlineData("""{"tag_name":"v2","name":"Other","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""", "a selected title is outside its pin")]
    [InlineData("""{"tag_name":"v2","name":"App 2","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"},{"name":"app-arm64.apk.evil.apk"}]}""", "an APK file name is outside its pin")]
    public async Task A_recorded_list_outside_the_pin_fails(string releases, string expected)
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(releases));

        // Assert
        result.FailureCount.ShouldBe(1);
        result.ProvedAnything.ShouldBeFalse();
        _scenario.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rejected_tag_that_is_eligible_fails()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Good},{Older}", reject: "\"v1\""));

        // Assert
        result.FailureCount.ShouldBe(1);
        _scenario.Output.ShouldContain("a rejected tag is eligible", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rejected_tag_counts_only_within_the_capture_window()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Good},{Older}", reject: "\"v1\""), new ReleaseSettings(captureWindow: 1));

        // Assert
        result.FailureCount.ShouldBe(0);
    }

    [Fact]
    public async Task Without_older_releases_only_the_newest_one_counts()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Empty},{Good}", settings: "\"fallbackToOlderReleases\": false"));

        // Assert
        result.FailureCount.ShouldBe(1);
    }

    [Fact]
    public async Task Another_order_checks_every_eligible_release()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Good},{Older}", settings: "\"sortMethodChoice\": \"smartname\"", want: "\"v2\",\"v1\""));

        // Assert
        result.FailureCount.ShouldBe(0);
        _scenario.Output.ShouldContain("every eligible release was checked", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filters_select_titles_and_files()
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy($"{Older},{Good}", settings: "\"filterReleaseTitlesByRegEx\": \"2\", \"apkFilterRegEx\": \"x86\", \"invertAPKFilter\": true"));

        // Assert
        result.FailureCount.ShouldBe(0);
    }

    [Theory]
    [InlineData("null", "^v2$", 0)]
    [InlineData("\"\"", "^v2$", 0)]
    [InlineData("\"  \"", "^v2$", 0)]
    [InlineData("\" App 2 \"", "^App 2$", 0)]
    [InlineData("\"App 2\"", "^v2$", 1)]
    [InlineData("null", "^App", 1)]
    public async Task A_title_filter_sees_the_trimmed_title_or_the_tag(string title, string filter, int failures)
    {
        // Arrange
        var release = $$"""{"tag_name":"v2","name":{{title}},"draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""";

        // Act
        var result = await _scenario.Check($$"""
            {
              "version": 1,
              "apps": [{ "name": "a", "source": "https://github.com/example/app", "obtainium": { "filterReleaseTitlesByRegEx": "{{filter}}" } }],
              "pins": { "a": { "tag": "^v2$", "asset": "app-arm64\\.apk", "want": ["v2"], "reject": [], "releases": [{{release}}] } }
            }
            """);

        // Assert
        result.FailureCount.ShouldBe(failures);
    }

    [Fact]
    public async Task Published_releases_are_requested_with_the_window()
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{Good}]");

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), new ReleaseSettings(window: 7), server);

        // Assert
        result.ShouldBe(new ReleaseCheckResult(1, 0, 1, 0, 0, 0, usedNetwork: true));
        result.ProvedAnything.ShouldBeTrue();
        var request = server.Requests.ShouldHaveSingleItem();
        request.RequestUri!.AbsoluteUri.ShouldBe("https://api.github.com/repos/example/app/releases?per_page=7");
        request.Headers.Accept.ShouldHaveSingleItem().MediaType.ShouldBe("application/vnd.github+json");
        request.Headers.UserAgent.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_failed_recorded_list_stops_before_the_network()
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, "[]");

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Older), handler: server);

        // Assert
        result.UsedNetwork.ShouldBeFalse();
        server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "not JSON")]
    [InlineData(HttpStatusCode.OK, "[3]")]
    [InlineData(HttpStatusCode.OK, "[{\"tag_name\":\"v2\"}]")]
    [InlineData(HttpStatusCode.NotFound, "[]")]
    [InlineData(HttpStatusCode.Found, "[]")]
    public async Task A_wrong_answer_is_a_failure(HttpStatusCode status, string body)
    {
        // Arrange
        using ReleaseServer server = new(status, body);

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.FailureCount.ShouldBe(1);
    }

    [Fact]
    public async Task An_answer_from_another_address_is_a_failure()
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{Good}]") { Redirected = new Uri("https://example.invalid/") };

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.FailureCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task A_limit_or_an_outage_proves_nothing(HttpStatusCode status)
    {
        // Arrange
        using ReleaseServer server = new(status, "[]");

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.ShouldBe(new ReleaseCheckResult(1, 0, 0, 1, 0, 0, usedNetwork: true));
        result.ProvedAnything.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_answer_proves_nothing(bool isTimeout)
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, "[]") { Failure = isTimeout ? new TaskCanceledException() : new HttpRequestException() };

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.UnprovenCount.ShouldBe(1);
    }

    [Theory]
    [InlineData("""{"packageName":"org.example.app","packages":[{"versionCode":7}]}""", 1)]
    [InlineData("""{"packageName":"org.example.other","packages":[{"versionCode":7}]}""", 0)]
    [InlineData("""{"packageName":"org.example.app","packages":[]}""", 0)]
    [InlineData("""{"packageName":"org.example.app","packages":[{"versionCode":0}]}""", 0)]
    public async Task A_store_app_needs_a_published_build(string body, int verified)
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, body);

        // Act
        var result = await _scenario.Check($$"""{ "version": 1, "apps": [{{FDroid}}], "pins": {} }""", handler: server, hasDetails: true);

        // Assert
        result.VerifiedCount.ShouldBe(verified);
        result.FailureCount.ShouldBe(1 - verified);
        server.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe("https://f-droid.org/api/v1/packages/org.example.app");
    }

    [Fact]
    public async Task Details_name_the_app_and_escape_its_text()
    {
        // Arrange
        var hostile = """{"tag_name":"v2\u001b[31m","name":"App 2","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""";
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{hostile}]");

        // Act
        _ = await _scenario.Check(ReleaseScenario.Policy(Good, tag: "^v2"), handler: server, hasDetails: true);

        // Assert
        _scenario.Output.ShouldContain("PRIVATE app", StringComparison.Ordinal);
        _scenario.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unsupported_source_is_counted_and_proves_nothing()
    {
        // Act
        var result = await _scenario.Check("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }], "pins": {} }""", hasDetails: true);

        // Assert
        result.UnsupportedCount.ShouldBe(1);
        result.ProvedAnything.ShouldBeFalse();
    }

    [Theory]
    [InlineData("^(?=v)v\\\\d$", "\"includePrereleases\": false", ".tag")]
    [InlineData("^(v)\\\\1$", "\"includePrereleases\": false", ".tag")]
    [InlineData("^v", "\"apkFilterRegEx\": \"(a\"", "$.apps[0].obtainium.apkFilterRegEx")]
    public async Task An_expression_that_cannot_be_used_is_refused_with_its_path(string tag, string settings, string path)
    {
        // Act
        Func<Task> act = async () => await _scenario.Check(ReleaseScenario.Policy(Good, tag: tag, settings: settings));
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("is not valid", StringComparison.Ordinal);
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"apkFilterRegEx\": \"(?<!x)a\"", "$.apps[0].obtainium.apkFilterRegEx")]
    [InlineData("\"filterReleaseTitlesByRegEx\": \"(?>a)\"", "$.apps[0].obtainium.filterReleaseTitlesByRegEx")]
    public async Task An_app_whose_filter_needs_backtracking_is_unsupported(string settings, string path)
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good, settings: settings));

        // Assert
        result.UnsupportedCount.ShouldBe(1);
        result.UnacknowledgedCount.ShouldBe(1);
        result.PinnedCount.ShouldBe(0);
        _scenario.Output.ShouldContain(path, StringComparison.Ordinal);
        _scenario.Output.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HTML")]
    [InlineData("FDroid")]
    [InlineData("github")]
    [InlineData("")]
    public async Task An_app_with_another_source_type_is_unsupported(string source)
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good, settings: $"\"overrideSource\": \"{source}\""));

        // Assert
        result.UnsupportedCount.ShouldBe(1);
        result.UnacknowledgedCount.ShouldBe(1);
        result.PinnedCount.ShouldBe(0);
        _scenario.Output.ShouldContain("$.apps[0].obtainium.overrideSource selects another source type", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"GitHub\"")]
    public async Task An_app_with_the_source_type_of_its_address_is_checked(string source)
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good, settings: "\"overrideSource\": " + source));

        // Assert
        result.ShouldBe(new ReleaseCheckResult(1, 0, 0, 0, 0, 0, usedNetwork: false));
    }

    [Theory]
    [InlineData("https://f-droid.org/packages/org.example.app", "FDroid", 0)]
    [InlineData("https://f-droid.org/packages/org.example.app", "HTML", 1)]
    [InlineData("https://github.com/example/app", "HTML", 1)]
    public async Task A_pin_is_optional_for_another_source_type(string address, string source, int unsupported)
    {
        // Act
        var result = await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "a", "source": "{{address}}", "obtainium": { "overrideSource": "{{source}}" } }], "pins": {} }""");

        // Assert
        result.UnsupportedCount.ShouldBe(unsupported);
    }

    [Fact]
    public async Task A_pin_of_a_store_app_is_refused_also_with_another_source_type()
    {
        // Act
        Func<Task> act = async () => await _scenario.Check("""{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/packages/org.example.app", "obtainium": { "overrideSource": "HTML" } }], "pins": { "a": {} } }""");
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("a pin without a GitHub app", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("packages/org.example.app")]
    [InlineData("packages/org.example.app/")]
    [InlineData("de/packages/org.example.app/")]
    public async Task A_store_address_names_its_package(string path)
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, """{"packageName":"org.example.app","packages":[{"versionCode":7}]}""");

        // Act
        var result = await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/{{path}}" }], "pins": {} }""", handler: server);

        // Assert
        result.VerifiedCount.ShouldBe(1);
        server.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe("https://f-droid.org/api/v1/packages/org.example.app");
    }

    [Theory]
    [InlineData("packages/a.b/c.d")]
    [InlineData("de/packages/a.b/c.d")]
    [InlineData("de/more/packages/a.b")]
    [InlineData("packages")]
    [InlineData("de/packages/")]
    [InlineData("repo/a.b")]
    [InlineData("a.b")]
    public async Task A_store_address_of_another_form_is_refused(string path)
    {
        // Act
        Func<Task> act = async () => await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/{{path}}" }], "pins": {} }""");
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("packages/<package>", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("includeDrafts", "true")]
    [InlineData("invertReleaseTitlesFilter", "true")]
    [InlineData("filterReleaseNotesByRegEx", "\"PRIVATE\"")]
    [InlineData("invertReleaseNotesFilter", "true")]
    [InlineData("useLatestAssetDateAsReleaseDate", "true")]
    [InlineData("GHReqPrefix", "\"PRIVATE.example.invalid\"")]
    public async Task An_app_with_a_setting_that_the_check_does_not_apply_is_unsupported(string name, string value)
    {
        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good, settings: $"\"{name}\": {value}"));

        // Assert
        result.UnsupportedCount.ShouldBe(1);
        result.PinnedCount.ShouldBe(0);
        _scenario.Output.ShouldContain($"$.apps[0].obtainium.{name}", StringComparison.Ordinal);
        _scenario.Output.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hostile_name_is_escaped_and_cut_in_the_report_of_apps_that_were_not_judged()
    {
        // Arrange
        var name = "\\u001b[31m\\n" + new string('a', 300);

        // Act
        _ = await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "{{name}}", "source": "https://f-droid.org/packages/org.example.app" }], "pins": {} }""", hasDetails: true);

        // Assert
        var line = _scenario.Output.Split('\n').Where(static line => line.Contains("not judged", StringComparison.Ordinal)).ShouldHaveSingleItem();
        line.ShouldContain("\\u001B[31m\\n", StringComparison.Ordinal);
        line.ShouldContain("... (cut)", StringComparison.Ordinal);
        line.ShouldNotContain("\u001b", StringComparison.Ordinal);
        line.ShouldNotContain(new string('a', 200), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Sources that only the network can judge, not judged: 2 (Source 1, Source 3).")]
    [InlineData(true, "Sources that only the network can judge, not judged: 2 (Source 1 \"PRIVATE store\", Source 3 \"b\").")]
    public async Task Without_a_network_the_store_apps_are_named_as_not_judged(bool hasDetails, string expected)
    {
        // Act
        var result = await _scenario.Check($$"""{ "version": 1, "apps": [{{FDroid}}, { "name": "a", "source": "https://example.invalid/a" }, { "name": "b", "source": "https://f-droid.org/packages/org.example.b" }], "pins": {} }""", hasDetails: hasDetails);

        // Assert
        result.NotJudgedCount.ShouldBe(2);
        _scenario.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[\"a\"]", 0)]
    [InlineData("[]", 1)]
    public async Task An_unsupported_source_is_acknowledged_by_its_name(string names, int expected)
    {
        // Act
        var result = await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }], "pins": {}, "acknowledgedUnsupported": {{names}} }""");

        // Assert
        result.UnsupportedCount.ShouldBe(1);
        result.UnacknowledgedCount.ShouldBe(expected);
    }

    [Theory]
    [InlineData("[\"PRIVATE\"]")]
    [InlineData("[\"b\"]")]
    [InlineData("[\"a\", \"a\"]")]
    [InlineData("[1]")]
    [InlineData("\"a\"")]
    public async Task An_acknowledgement_that_names_no_unsupported_app_is_refused(string names)
    {
        // Act
        Func<Task> act = async () => await _scenario.Check($$"""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }, { "name": "b", "source": "https://f-droid.org/packages/org.example.app" }], "pins": {}, "acknowledgedUnsupported": {{names}} }""");
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("$.acknowledgedUnsupported", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expression_with_nested_repeats_is_matched_without_backtracking()
    {
        // Arrange
        var title = new string('a', 5000);
        var release = $$"""{"tag_name":"v2","name":"{{title}}!","draft":false,"prerelease":false,"assets":[{"name":"app-arm64.apk"}]}""";

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(release, settings: "\"filterReleaseTitlesByRegEx\": \"^(a+)+$\""));

        // Assert
        result.FailureCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(256, 0)]
    [InlineData(257, 1)]
    public async Task A_release_has_a_limited_number_of_apk_files(int count, int failures)
    {
        // Arrange
        var assets = string.Join(',', Enumerable.Range(0, count).Select(static index => $$"""{"name":"app-a{{index}}.apk"}"""));
        using ReleaseServer server = new(HttpStatusCode.OK, $$"""[{"tag_name":"v2","name":"App 2","draft":false,"prerelease":false,"assets":[{{assets}}]}]""");

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.FailureCount.ShouldBe(failures);
    }

    [Fact]
    public async Task Details_cut_a_long_tag()
    {
        // Arrange
        var tag = "v2" + new string('x', 300);
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{Good.Replace("v2", tag, StringComparison.Ordinal)}]");

        // Act
        _ = await _scenario.Check(ReleaseScenario.Policy(Good, tag: "^v2"), handler: server, hasDetails: true);

        // Assert
        _scenario.Output.ShouldContain(tag[..200] + "... (cut)", StringComparison.Ordinal);
        _scenario.Output.ShouldNotContain(tag[..201], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_carries_no_credential()
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{Good}]");

        // Act
        _ = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        var request = server.Requests.ShouldHaveSingleItem();
        request.Headers.Authorization.ShouldBeNull();
        request.Headers.Select(static header => header.Key).Order(StringComparer.Ordinal).ToArray().ShouldBe(["Accept", "User-Agent"]);
    }

    [Fact]
    public async Task A_request_ends_after_20_seconds_and_proves_nothing()
    {
        // Arrange
        ImmediateTimeProvider time = new();
        using ReleaseServer server = new(HttpStatusCode.OK, "[]") { IsSilent = true };

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server, time: time);

        // Assert
        result.UnprovenCount.ShouldBe(1);
        time.Limits.ShouldBe([TimeSpan.FromSeconds(20)]);
    }

    [Fact]
    public async Task An_answer_above_32_mebibytes_is_a_failure()
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, $"[{Good}]" + new string(' ', 32 * 1024 * 1024));

        // Act
        var result = await _scenario.Check(ReleaseScenario.Policy(Good), handler: server);

        // Assert
        result.FailureCount.ShouldBe(1);
    }

    [Theory]
    [InlineData("""{ "version": 1, "apps": [], "pins": {} }""", "1 to 1024 apps")]
    [InlineData("""{ "version": 1, "apps": [3], "pins": {} }""", "App 1")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "PRIVATE", "source": "https://github.com/example/app" }], "pins": {} }""", "a pin with releases")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }], "pins": { "PRIVATE": {} } }""", "a pin without a GitHub app")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "http://github.com/example/app" }], "pins": {} }""", "must be an https address")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app/" }, { "name": "b", "source": "https://github.com/example/app" }], "pins": { "a": { "releases": [], "tag": "a", "asset": "a", "want": [], "reject": [] } } }""", "used twice")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app" }], "pins": { "a": { "releases": [], "tag": "(PRIVATE", "asset": "a", "want": [], "reject": [] } } }""", "is not valid")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app" }], "pins": { "a": { "releases": [], "tag": "a", "asset": "a", "want": [3], "reject": [] } } }""", "list of tags")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app" }], "pins": { "a": { "releases": [], "tag": "a", "asset": "a", "want": [], "reject": [], "window": 0 } } }""", "from 1 to 100")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/" }], "pins": {} }""", "must be packages/<package>")]
    public void An_invalid_policy_is_refused_without_its_values(string policy, string expected)
    {
        // Act
        Func<object?> act = () => ReleaseCheck.Create(Encoding.UTF8.GetBytes(policy), new ReleaseSettings(), hasDetails: false);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ToString().ShouldContain(expected, StringComparison.Ordinal);
        exception.ToString().ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_settings_are_refused()
    {
        // Act, Assert
        Func<object?> act = static () => ReleaseCheck.Create("{}"u8, new ReleaseSettings(window: 0), hasDetails: false);
        act.ShouldThrow<InvalidOperationException>();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
