namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the edges of the roster grammar: what a matcher does with missing, empty and structured values, and the size limits.</summary>
public sealed class TemplateEdgeTests
{
    private const string Rows = "rows:\n  - {id: r, s: abc, m: {a: 1}, n: ~}\n";
    private const string People = "people:\n  - {username: alice}\n";

    [Theory]
    [InlineData("{n: {contains: ~}}", "[]")]
    [InlineData("{missing: {contains: ~}}", "[]")]
    [InlineData("{n: x}", "[]")]
    [InlineData("{id: ~}", "[]")]
    [InlineData("{m: x}", "[]")]
    [InlineData("{s: [abc]}", "[]")]
    [InlineData("{n: ~}", "[\"r\"]")]
    [InlineData("{m: {in: [x]}}", "[]")]
    public async Task A_matcher_never_equates_missing_or_structured_values_with_text(string where, string expected)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);

        // Act
        var json = await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: " + where + "\n    as: \"{id}\"\n");

        // Assert
        json.ShouldBe("{\"names\": " + expected + "}");
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public async Task A_decimal_of_at_most_32_characters_is_written_as_a_number(int length, bool number)
    {
        // Arrange
        using var store = new CustodyStore();
        var spelled = "1." + new string('0', length - 2);
        store.Write("rows.yaml", $"rows:\n  - {{id: r, v: {spelled}}}\n");

        // Act
        var json = await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {v: \"{v}\"}\n");

        // Assert
        json.ShouldBe("{\"values\": [{\"v\": " + (number ? spelled : "\"" + spelled + "\"") + "}]}");
    }

    [Fact]
    public async Task An_empty_plain_value_is_null()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - id: r\n    v:\n");

        // Act
        var json = await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {v: \"{v}\"}\n");

        // Assert
        json.ShouldBe("{\"values\": [{\"v\": null}]}");
    }

    [Theory]
    [InlineData("v: {foo: 1}", "{\"v\": {\"foo\": 1}}")]
    [InlineData("v: {each: 1, other: 2}", "{\"v\": {\"each\": 1, \"other\": 2}}")]
    [InlineData("v: {include: 1, other: 2}", "{\"v\": {\"include\": 1, \"other\": 2}}")]
    [InlineData("v: {other: 2, each: 1}", "{\"v\": {\"other\": 2, \"each\": 1}}")]
    public async Task A_mapping_that_is_not_just_each_or_include_stays_as_it_was_written(string declaration, string expected)
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        var json = await TemplateRun.Expand(store, People, declaration + "\n");

        // Assert
        json.ShouldBe(expected);
    }

    [Fact]
    public async Task A_file_source_without_a_path_is_refused_as_a_path()
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: \"#rows\"}\n    as: x\n");
        var exception = await expand.ShouldThrow<CustodyRefusalException>();

        // Assert
        exception.Message.ShouldBe("A roster file is a relative path inside the site store.");
    }

    [Fact]
    public async Task A_braces_only_text_is_an_empty_placeholder()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {id: r}\n");

        // Act
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{}\"\n");
        var exception = await expand.ShouldThrow<FormatException>();

        // Assert
        exception.Message.ShouldStartWith("A placeholder is a field name", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1_048_568, true)]
    [InlineData(1_048_569, false)]
    public async Task An_expanded_declaration_is_at_most_one_mebibyte(int length, bool allowed)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("big.yaml", new string('x', length));

        // Act
        Func<Task<string>> expand = async () => await TemplateRun.Expand(store, People, "v:\n  include: {file: big.yaml}\n");

        // Assert
        if (allowed)
        {
            var json = await expand();
            json.Length.ShouldBeGreaterThan(length);
        }
        else
        {
            var exception = await expand.ShouldThrow<FormatException>();
            exception.Message.ShouldBe("The expanded declaration is too large.");
        }
    }

    [Theory]
    [InlineData("v: !t {each: {from: {file: rows.yaml#rows}, as: x}}")]
    [InlineData("v: !t {include: {file: rows.yaml#rows}}")]
    [InlineData("v: &a {foo: 1}\nw: *a")]
    public async Task A_tagged_or_aliased_value_is_refused(string declaration)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);

        // Act
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, declaration + "\n");
        var exception = await expand.ShouldThrow<FormatException>();

        // Assert
        exception.Message.ShouldBe("A roster or template value cannot be tagged or an alias.");
    }

    [Fact]
    public async Task A_list_cannot_be_written_into_text_and_a_template_mapping_has_unique_keys()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {id: r, l: [a], m: {a: 1}}\n");
        Func<Task> into = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"x{l}\"\n");
        Func<Task> duplicate = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {a: 1, a: 2}\n");

        // Act, Assert
        var unwritable = await into.ShouldThrow<FormatException>();
        unwritable.Message.ShouldBe("Only text, flags and numbers can be written into text.");
        var duplicated = await duplicate.ShouldThrow<FormatException>();
        duplicated.Message.ShouldBe("A template mapping needs unique text keys.");
    }
}
