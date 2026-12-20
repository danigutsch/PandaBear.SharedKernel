namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how a template turns roster rows into a list, and that the rest of the declaration is left alone.</summary>
public sealed class TemplateExpansionTests
{
    [Fact]
    public async Task Only_the_template_is_replaced_and_comments_and_neighbours_are_kept()
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        var json = await TemplateRun.Json(store, "# a comment\nversion: 1\n" + TemplateRun.Everyone + "after: kept # trailing\n");

        // Assert
        json.ShouldBe("{\"version\": 1, \"names\": [\"alice\", \"bob\", \"carol\"], \"after\": \"kept\"}");
    }

    [Fact]
    public async Task A_template_in_a_flow_mapping_and_two_templates_in_one_declaration_are_expanded()
    {
        // Arrange
        using var store = new CustodyStore();
        var text = "first: {each: {from: {secret: 'people.sops.yaml#people'}, as: '{email}'}}\nsecond:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      jellyfin: false\n    as: '{username}'\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"first\": [\"alice@example.test\", \"bob@example.test\", \"carol@example.test\"], \"second\": [\"carol\"]}");
    }

    [Theory]
    [InlineData("jellyfin: true", "[\"alice\", \"bob\"]")]
    [InlineData("jellyfin: false", "[\"carol\"]")]
    [InlineData("authentik_groups: admins", "[\"alice\"]")]
    [InlineData("authentik_groups: {contains: guests}", "[\"carol\"]")]
    [InlineData("username: {not: alice}", "[\"bob\", \"carol\"]")]
    [InlineData("username: {in: [alice, carol]}", "[\"alice\", \"carol\"]")]
    [InlineData("{username: bob}", "[\"bob\"]")]
    [InlineData("{missing: x}", "[]")]
    [InlineData("missing: {contains: x}", "[]")]
    public async Task A_condition_chooses_rows(string condition, string expected)
    {
        // Arrange
        using var store = new CustodyStore();
        var text = "names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      " + condition + "\n    as: \"{username}\"\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"names\": " + expected + "}");
    }

    [Fact]
    public async Task A_list_of_conditions_holds_when_one_of_them_does()
    {
        // Arrange
        using var store = new CustodyStore();
        var text = "names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      - username: alice\n      - jellyfin: false\n    as: \"{username}\"\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"names\": [\"alice\", \"carol\"]}");
    }

    [Fact]
    public async Task Typed_fields_keep_their_type_and_text_is_escaped()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {name: 'a \"quoted\" \\ name é', count: 3, on: true, off: false, none: ~, tags: [x, '7']}\n");
        var text = "rows:\n  each:\n    from:\n      file: rows.yaml#rows\n    as:\n      name: \"{name}\"\n      count: \"{count}\"\n      on: \"{on}\"\n      off: \"{off}\"\n      none: \"{none}\"\n      tags: \"{tags}\"\n      literal: true\n      number: 7\n      text: \"n={count} on={on}\"\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"rows\": [{\"name\": \"a \\\"quoted\\\" \\\\ name é\", \"count\": 3, \"on\": true, \"off\": false, \"none\": null, \"tags\": [\"x\", \"7\"], \"literal\": true, \"number\": 7, \"text\": \"n=3 on=true\"}]}");
    }

    [Fact]
    public async Task Doubled_braces_are_literal_braces()
    {
        // Arrange
        using var store = new CustodyStore();
        var text = "names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      username: alice\n    as: \"{{{username}}} and }}\"\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"names\": [\"{alice} and }\"]}");
    }

    [Fact]
    public async Task A_lookup_binds_the_one_row_it_finds_for_the_condition_to_use()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {name: laptop, person: alice}\n  - {name: phone, person: carol}\n");
        var text = "rows:\n  each:\n    from:\n      file: rows.yaml#rows\n    with:\n      owner:\n        from:\n          secret: people.sops.yaml#people\n        where:\n          username: \"{person}\"\n    where:\n      \"{owner.jellyfin}\": true\n    as: \"{name} {owner.email}\"\n";

        // Act
        var json = await TemplateRun.Json(store, text);

        // Assert
        json.ShouldBe("{\"rows\": [\"laptop alice@example.test\"]}");
    }

    [Fact]
    public void Text_without_a_template_is_read_without_any_custody()
    {
        // Act, Assert
        TemplateRun.JsonWithoutCustody("version: 1\nlist: [a, b]\n").ShouldBe("{\"version\": 1, \"list\": [\"a\", \"b\"]}");
    }

    [Fact]
    public async Task A_roster_is_read_once_for_the_whole_run()
    {
        // Arrange
        using var store = new CustodyStore();
        var text = TemplateRun.Everyone + "again:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    as: \"{email}\"\n";

        // Act
        await TemplateRun.Json(store, text);

        // Assert
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("people.sops.yaml#people");
    }
}
