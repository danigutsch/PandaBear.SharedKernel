using static SharedKernel.Workstation.Tests.Unit.TerminalScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how declared settings of Windows Terminal enter an installed file with comments.</summary>
[Trait(TestTraitNames.CapabilityName, "TerminalSettings")]
public sealed class TerminalSettingsTests
{
    private const string First = "{aaaaaaaa-0000-4000-8000-000000000001}";

    [Theory]
    [InlineData("""{ "a": 1 /* one */, "b": 2, }""", """{ "a": 3 }""", """{ "a": 3 /* one */, "b": 2, }""")]
    [InlineData("{\r\n  // why\r\n  \"a\": \"\\u0061\", // end\r\n}\r\n", """{ "b": [1] }""", "{\r\n  // why\r\n  \"a\": \"\\u0061\", \"b\": [1], // end\r\n}\r\n")]
    [InlineData("{ /* empty */ }", """{ "a b": null }""", """{ /* empty */ "a b": null}""")]
    [InlineData("\ufeff{ \"a\": 1 }", """{ "a": 2 }""", "\ufeff{ \"a\": 2 }")]
    [InlineData("""{ "a": [1, /* two */ 2] }""", """{ "a": [3] }""", """{ "a": [3] }""")]
    [InlineData("""{ "a": [1, 2], /* same */ }""", """{ "a": [1, 2] }""", """{ "a": [1, 2], /* same */ }""")]
    public void Everything_around_a_changed_value_stays(string installed, string source, string expected)
    {
        // Act
        var merged = Merge(installed, source);

        // Assert
        merged.ShouldBe(expected);
        Merge(merged, source).ShouldBe(merged);
    }

    [Theory]
    [InlineData("actions", """{"id":"a","command":"x"}""", """{"id":"a","name":"mine"}""", """{"id":"a","name":"mine","command":"x"}""")]
    [InlineData("actions", """{"id":"a"}""", """{"command":"mine"}""", """{"command":"mine"},{"id":"a"}""")]
    [InlineData("keybindings", """{"id":"a","keys":"ctrl+shift+f"}""", """{"id":"mine","keys":["Shift+Ctrl+F"]}""", """{"id":"a","keys":"ctrl+shift+f"}""")]
    [InlineData("keybindings", """{"id":"a","keys":"ctrl+f"}""", """{"id":"mine","keys":["ctrl+k","ctrl+f"]}""", """{"id":"mine","keys":["ctrl+k","ctrl+f"]},{"id":"a","keys":"ctrl+f"}""")]
    [InlineData("newTabMenu", """{"type":"remainingProfiles"}""", """{"type":"folder","entries":[{"type":"remainingProfiles"}]}""", """{"type":"folder","entries":[{"type":"remainingProfiles"}]}""")]
    [InlineData("newTabMenu", """{"type":"remainingProfiles"}""", """{"type":"separator"}""", """{"type":"separator"},{"type":"remainingProfiles"}""")]
    [InlineData("schemes", """{"name":"New"}""", """{"name":"Mine"}""", """{"name":"Mine"},{"name":"New"}""")]
    [InlineData("themes", """{"name":"Mine","tab":{"a":1}}""", """{"name":"Mine","tab":{"b":2}}""", """{"name":"Mine","tab":{"b":2,"a":1}}""")]
    public void An_entry_of_a_list_is_found_by_its_name(string list, string declared, string installed, string expected)
    {
        // Act
        var merged = Merge($$"""{"{{list}}":[{{installed}}]}""", $$"""{"{{list}}":[{{declared}}]}""");

        // Assert
        merged.ShouldHold($$"""{"{{list}}":[{{expected}}]}""");
    }

    [Theory]
    [InlineData($$"""{"guid":"{{First}}","hidden":true}""", """{"guid":"{AAAAAAAA-0000-4000-8000-000000000001}","name":"Mine"}""", """{"guid":"{aaaaaaaa-0000-4000-8000-000000000001}","name":"Mine","hidden":true}""")]
    [InlineData($$"""{"guid":"{{First}}"}""", """{"name":"Mine"}""", """{"name":"Mine"},{"guid":"{aaaaaaaa-0000-4000-8000-000000000001}"}""")]
    [InlineData("""{"name":"Shell","source":"Generator","hidden":true}""", """{"name":"Shell","source":"Generator"},{"name":"Shell"}""", """{"name":"Shell","source":"Generator","hidden":true},{"name":"Shell"}""")]
    [InlineData("""{"name":"Shell","source":"Generator"}""", """{"name":"Mine"}""", """{"name":"Mine"}""")]
    [InlineData("""{"name":"Mine","colorScheme":{"light":"Day"}}""", """{"name":"Mine","colorScheme":"Night"}""", """{"name":"Mine","colorScheme":{"dark":"Night","light":"Day"}}""")]
    [InlineData("""{"name":"Mine","font":{"face":"New"}}""", """{"name":"Mine","font":{"size":13}}""", """{"name":"Mine","font":{"size":13,"face":"New"}}""")]
    public void A_profile_is_changed_when_it_is_installed_and_added_only_with_a_GUID(string declared, string installed, string expected)
    {
        // Act
        var merged = Merge($$$"""{"profiles":{"list":[{{{installed}}}]}}""", $$$"""{"profiles":{"list":[{{{declared}}}]}}""");

        // Assert
        merged.ShouldHold($$$"""{"profiles":{"list":[{{{expected}}}]}}""");
    }

    [Fact]
    public void A_list_without_an_object_around_it_keeps_its_comments()
    {
        // Arrange
        const string source = """{"profiles":{"defaults":{"font":{"face":"Example"}},"list":[{"guid":"{aaaaaaaa-0000-4000-8000-000000000001}"}]}}""";

        // Act
        var merged = Merge("""{"profiles":[/* kept */{"name":"Mine"}]}""", source);

        // Assert
        merged.ShouldContain("""{"list": [/* kept */{"name":"Mine"}, """, StringComparison.Ordinal);
        merged.ShouldHold("""{"profiles":{"list":[{"name":"Mine"},{"guid":"{aaaaaaaa-0000-4000-8000-000000000001}"}],"defaults":{"font":{"face":"Example"}}}}""");
        Merge(merged, source).ShouldBe(merged);
    }

    [Fact]
    public void A_missing_file_gets_the_declared_settings()
    {
        // Act
        var created = Merge(null, """{ "schemes": [], /* why */ "copyOnSelect": true, "profiles": { "defaults": {} } }""");

        // Assert
        created.ShouldBe("{\n  \"schemes\": [],\n  \"copyOnSelect\": true,\n  \"profiles\": {\n    \"defaults\": {}\n  }\n}\n");
    }

    [Theory]
    [InlineData("{secret", "{}", "The installed file is not a JSON object with distinct member names.")]
    [InlineData("[]", "{}", "The installed file is not a JSON object with distinct member names.")]
    [InlineData("""{"secret":1,"secret":2}""", "{}", "The installed file is not a JSON object with distinct member names.")]
    [InlineData("{}", "{secret", "The source is not a JSON object with distinct member names.")]
    [InlineData("""{"actions":{}}""", """{"actions":[]}""", "actions must be an array.")]
    [InlineData("""{"profiles":1}""", """{"profiles":{}}""", "profiles must be an object or an array.")]
    [InlineData("""{"profiles":{"defaults":1}}""", """{"profiles":{"defaults":{}}}""", "defaults must be an object.")]
    [InlineData("{}", """{"profiles":[]}""", "profiles must be an object in the source.")]
    [InlineData("{}", """{"profiles":{"other":1}}""", "profiles can only have the object defaults and the array list in the source.")]
    [InlineData("{}", """{"actions":1}""", "actions must be an array in the source.")]
    [InlineData("{}", """{"actions":[{"command":"x"}]}""", "Every entry of actions in the source must be an object with an id.")]
    [InlineData("{}", """{"keybindings":[1]}""", "Every entry of keybindings in the source must be an object with one key chord as keys.")]
    [InlineData("{}", """{"newTabMenu":[{}]}""", "Every entry of newTabMenu in the source must be an object with a type.")]
    [InlineData("{}", """{"themes":[{}]}""", "Every entry of themes in the source must be an object with a name.")]
    [InlineData("{}", """{"profiles":{"list":[{"guid":"x"}]}}""", "Every entry of profiles in the source must be an object with a guid, or a name.")]
    public void Settings_of_another_shape_are_refused_without_a_quote(string installed, string source, string expected)
    {
        // Arrange
        Action merge = () => Merge(installed, source);

        // Act, Assert
        var message = merge.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldEndWith(expected, StringComparison.Ordinal);
        message.Contains("secret", StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public async Task The_kind_changes_the_installed_file_once()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("terminal", """{ "copyOnSelect": true }""")
            .WithInstalled("settings.json", """{ "copyOnSelect": false /* mine */ }""")
            .Step(new HomeFile("terminal", "settings.json", "terminal-settings"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.Installed("settings.json").ShouldBe("""{ "copyOnSelect": true /* mine */ }""");
        await StepRun.ShouldBeSatisfied(step);
    }
}
