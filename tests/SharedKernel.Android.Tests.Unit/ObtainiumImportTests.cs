using System.Text.Json.Nodes;
using static SharedKernel.Android.Tests.Unit.ImportSamples;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests how a declaration and an export become an import file or links.</summary>
[Trait(TestTraitNames.CapabilityName, "ObtainiumImport")]
public sealed class ObtainiumImportTests
{
    [Fact]
    public void The_file_has_the_known_apps_in_the_order_of_the_declaration()
    {
        // Act
        var import = Create();
        var apps = Apps(import);

        // Assert
        import.UndiscoveredCount.ShouldBe(1);
        apps.Select(static app => app["id"]!.GetValue<string>()).ShouldBe(["org.example.first", "org.example.second"]);
        apps[0]["name"]!.GetValue<string>().ShouldBe("First");
        apps[0]["allowIdChange"]!.GetValue<bool>().ShouldBeTrue();
        apps[0]["preferredApkIndex"]!.GetValue<int>().ShouldBe(2);
    }

    [Fact]
    public void Preferences_of_the_phone_stay_and_managed_settings_win()
    {
        // Act
        var second = Apps(Create())[1];
        var settings = JsonNode.Parse(second["additionalSettings"]!.GetValue<string>())!;

        // Assert
        second["pinned"]!.GetValue<bool>().ShouldBeTrue();
        second.ContainsKey("latestVersion").ShouldBeFalse();
        settings["custom"]!.GetValue<int>().ShouldBe(7);
        settings["trackOnly"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Theory]
    [InlineData("includeDrafts", "true", "false")]
    [InlineData("invertReleaseTitlesFilter", "true", "false")]
    [InlineData("filterReleaseNotesByRegEx", "\"beta\"", "\"\"")]
    [InlineData("invertReleaseNotesFilter", "true", "false")]
    [InlineData("useLatestAssetDateAsReleaseDate", "true", "false")]
    [InlineData("GHReqPrefix", "\"proxy.example.invalid\"", "\"\"")]
    public void A_release_setting_that_is_not_declared_is_reset(string name, string stored, string expected)
    {
        // Arrange
        JsonObject app = new() { ["id"] = "org.example.first", ["author"] = "example", ["url"] = "https://github.com/example/first", ["additionalSettings"] = $$"""{"{{name}}":{{stored}}}""" };
        JsonObject export = new() { ["apps"] = new JsonArray(app) };

        // Act
        var import = Create(export: export.ToJsonString());

        // Assert
        var settings = JsonNode.Parse(Apps(import)[0]["additionalSettings"]!.GetValue<string>())!;
        settings[name]!.ToJsonString().ShouldBe(expected);
    }

    [Fact]
    public void The_link_file_starts_with_the_unknown_apps()
    {
        // Act
        var links = Links(30000);

        // Assert
        links[0].ShouldBe("obtainium://add/" + Uri.EscapeDataString("https://github.com/example/new?tab=a b"));
        links.ShouldHaveCount(2);
        links[1].ShouldStartWith("obtainium://apps/%5B%7B", StringComparison.Ordinal);
    }

    [Fact]
    public void A_batch_splits_between_two_apps_at_the_limit()
    {
        // Arrange
        var limit = Links(30000)[1].Length;

        // Act
        var exact = Links(limit);
        var split = Links(limit - 1);

        // Assert
        exact.ShouldHaveCount(2);
        split.ShouldHaveCount(3);
        split.ShouldNotContain(link => link.Length >= limit);
    }

    [Fact]
    public void An_app_longer_than_the_limit_is_refused()
    {
        // Act
        Func<object?> act = static () => Create().ToLinkFile(100);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("linkLimit", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "version": 2, "apps": [] }""", "needs version 1")]
    [InlineData("""{ "version": 1, "apps": [], "apps": [] }""", "not valid JSON")]
    [InlineData("[]", "must be a JSON object")]
    [InlineData("""{ "version": 1, "apps": [3] }""", "Declared app 1")]
    [InlineData("""{ "version": 1, "apps": [{ "name": " ", "source": "https://github.com/example/first" }] }""", "name must be text")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "PRIVATE", "source": "ftp://PRIVATE.example.invalid" }] }""", "http or https")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "PRIVATE", "source": "https://u:PRIVATE@example.invalid/a" }] }""", "without user information")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }, { "name": "b", "source": "https://EXAMPLE.invalid/a/" }] }""", "Declared app 2: the source is declared twice")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a", "obtainium": { "PRIVATE": true } }] }""", "unknown setting")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a", "obtainium": { "trackOnly": "PRIVATE" } }] }""", "unknown setting")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a", "obtainium": { "overrideSource": 3 } }] }""", "unknown setting")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a", "obtainium": { "apkFilterRegEx": null } }] }""", "unknown setting")]
    [InlineData("""{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a", "obtainium": [] }] }""", "must be an object")]
    public void An_invalid_declaration_is_refused_without_its_values(string declaration, string expected)
    {
        // Act
        Func<object?> act = () => Create(declaration);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "apps": [], "settings": { "githubToken": "PRIVATE" } }""", "no settings of the app itself")]
    [InlineData("{}", "needs apps")]
    [InlineData("""{ "apps": [3] }""", "Exported app 1")]
    [InlineData("""{ "apps": [{ "id": "a", "url": "https://example.invalid/a" }, { "id": "a", "url": "https://example.invalid/b" }] }""", "Exported app 2")]
    [InlineData("""{ "apps": [{ "id": "a", "url": "https://github.com/example/first" }] }""", "no author")]
    [InlineData("""{ "apps": [{ "id": "a", "author": "a", "url": "https://github.com/example/first", "additionalSettings": "[]" }] }""", "must be a JSON object")]
    public void An_invalid_export_is_refused_without_its_values(string export, string expected)
    {
        // Act
        Func<object?> act = () => Create(export: export);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }
}
