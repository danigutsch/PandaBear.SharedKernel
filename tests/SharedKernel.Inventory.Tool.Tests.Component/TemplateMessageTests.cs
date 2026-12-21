namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each way a roster template can be wrong is refused with its own fixed message, which names no value, key or path of the site.</summary>
public sealed class TemplateMessageTests
{
    private const string Rows = "rows:\n  - {id: r, v: 1}\n";
    private const string People = "people:\n  - {username: alice}\n";

    /// <summary>Gets each wrong template with the start of the message that it is refused with.</summary>
    public static TheoryData<string, string, string> Refusals => new()
    {
        { "with_not_mapping", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    with: x\n    as: x\n", "with is a mapping of lookups." },
        { "lookup_none", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    with:\n      o:\n        from: {file: rows.yaml#rows}\n        where: {id: nobody}\n    as: x\n", "A lookup finds exactly one row and a name that the row does not have already." },
        { "lookup_name_taken", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    with:\n      id:\n        from: {file: rows.yaml#rows}\n        where: {id: r}\n    as: x\n", "A lookup finds exactly one row and a name that the row does not have already." },
        { "placeholder_missing", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{nope}\"\n", "A placeholder names a field that no row has." },
        { "placeholder_deep_missing", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id.deeper}\"\n", "A placeholder names a field that no row has." },
        { "source_two_kinds", "names:\n  each:\n    from: {file: rows.yaml#rows, secret: people.sops.yaml#people}\n    as: x\n", "A source names exactly one of secret and file." },
        { "secret_not_sops", "names:\n  each:\n    from: {secret: rows.yaml#rows}\n    as: x\n", "A secret source is" },
        { "file_missing_key", "names:\n  each:\n    from: {file: rows.yaml#nothing}\n    as: x\n", "A file source names a key that is not there." },
        { "file_not_list", "names:\n  each:\n    from: {file: rows.yaml}\n    as: x\n", "A source must name a list of at most 10000 mappings." },
        { "tagged_value", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: !tag x\n", "A template value cannot be tagged" },
        { "closing_brace", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"a}b\"\n", "A closing brace needs to be doubled." },
        { "unclosed", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id\"\n", "A placeholder is not closed." },
        { "bad_placeholder", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id|upper|upper}\"\n", "A placeholder is a field name with an optional |upper." },
        { "empty_placeholder", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"x{}\"\n", "A placeholder is a field name with an optional |upper." },
        { "bad_name_char", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{i d}\"\n", "A placeholder is a field name with an optional |upper." },
        { "bad_filter", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id|lower}\"\n", "The only placeholder filter is upper." },
        { "too_long", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id}xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\"\n", "A template text is too long." },
        { "where_tagged", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: !t {id: r}\n    as: x\n", "A condition cannot be tagged or anchored." },
        { "where_scalar", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: x\n    as: x\n", "A condition is a mapping or a sequence of mappings." },
        { "where_empty_key", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: {\"\": r}\n    as: x\n", "A condition names a field." },
        { "where_bad_matcher", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: {id: {bogus: r}}\n    as: x\n", "A matcher is in, contains, not or present." },
        { "where_in_scalar", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: {id: {in: r}}\n    as: x\n", "in needs a list." },
        { "where_present_text", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: {id: {present: maybe}}\n    as: x\n", "present needs true or false." },
        { "nests_too_deeply", "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as:\n      a:\n        each:\n          from: {file: rows.yaml#rows}\n          as:\n            a:\n              each:\n                from: {file: rows.yaml#rows}\n                as:\n                  a:\n                    each:\n                      from: {file: rows.yaml#rows}\n                      as:\n                        a:\n                          each:\n                            from: {file: rows.yaml#rows}\n                            as:\n                              x\n", "A template nests too deeply." },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Each_wrong_template_is_refused_with_its_own_message(string name, string declaration, string message)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, declaration);

        // Act
        var refusal = await expand.ShouldThrow<FormatException>();

        // Assert
        refusal.Message.ShouldStartWith(message, StringComparison.Ordinal);
        name.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_template_that_expands_beyond_the_size_limit_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n" + string.Concat(Enumerable.Range(0, 2500).Select(static i => $"  - {{id: r{i}, big: {new string('x', 300)}}}\n")));

        // Act
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {a: \"{big}\", b: \"{big}\"}\n");

        // Assert
        var exception = await expand.ShouldThrow<FormatException>();
        exception.Message.ShouldBe("The expanded declaration is too large.");
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(10_001, false)]
    public async Task A_source_has_at_most_ten_thousand_rows(int rows, bool allowed)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n" + string.Concat(Enumerable.Range(0, rows).Select(static i => $"  - {{id: r{i}}}\n")));

        // Act
        Func<Task<string>> expand = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: {id: r0}\n    as: \"{id}\"\n");

        // Assert
        if (allowed)
        {
            var json = await expand();
            json.ShouldBe("{\"names\": [\"r0\"]}");
        }
        else
        {
            await expand.ShouldThrow<FormatException>();
        }
    }

    [Theory]
    [InlineData("~", "null")]
    [InlineData("null", "null")]
    [InlineData("Null", "null")]
    [InlineData("NULL", "null")]
    [InlineData("''", "\"\"")]
    [InlineData("007", "007")]
    [InlineData("+5", "+5")]
    [InlineData("-5", "-5")]
    [InlineData("5", "5")]
    [InlineData("1.5e3", "1.5e3")]
    [InlineData("e", "\"e\"")]
    [InlineData("0x10", "\"0x10\"")]
    [InlineData("1_0", "\"1_0\"")]
    [InlineData("12345678901234567890123456789012.5", "\"12345678901234567890123456789012.5\"")]
    public async Task A_plain_scalar_keeps_its_type_and_a_lookalike_stays_text(string spelled, string written)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", $"rows:\n  - {{id: r, v: {spelled}}}\n");

        // Act
        var json = await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {v: \"{v}\"}\n");

        // Assert
        json.ShouldBe("{\"values\": [{\"v\": " + written + "}]}");
    }

    [Theory]
    [InlineData("\"{id}{v}\"", "\"r1\"")]
    [InlineData("\"{{id}}\"", "\"{id}\"")]
    [InlineData("\"{id}\"", "\"r\"")]
    [InlineData("\"{v}\"", "1")]
    [InlineData("\"x{v}\"", "\"x1\"")]
    [InlineData("\"{v}x\"", "\"1x\"")]
    [InlineData("\"{id|upper}\"", "\"R\"")]
    public async Task Placeholders_are_one_value_when_they_are_the_whole_text_and_text_otherwise(string text, string written)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);

        // Act
        var json = await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: " + text + "\n");

        // Assert
        json.ShouldBe("{\"values\": [" + written + "]}");
    }

    [Theory]
    [InlineData("{s: {present: true}}", "[\"r\"]")]
    [InlineData("{e: {present: true}}", "[]")]
    [InlineData("{l: {present: true}}", "[\"r\"]")]
    [InlineData("{el: {present: true}}", "[]")]
    [InlineData("{z: {present: true}}", "[\"r\"]")]
    [InlineData("{f: {present: true}}", "[]")]
    [InlineData("{z: {present: false}}", "[]")]
    [InlineData("{s: {contains: abc}}", "[\"r\"]")]
    [InlineData("{s: {contains: abd}}", "[]")]
    [InlineData("{n: {contains: abc}}", "[]")]
    [InlineData("{l: {contains: p}}", "[\"r\"]")]
    [InlineData("{\"{id\": r}", "[]")]
    [InlineData("{\"{id}\": r}", "[\"r\"]")]
    public async Task Matchers_judge_strings_lists_numbers_and_missing_fields(string where, string expected)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {id: r, s: abc, e: '', l: [p, q], el: [], z: 0, f: false, n: ~}\n");

        // Act
        var json = await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    where: " + where + "\n    as: \"{id}\"\n");

        // Assert
        json.ShouldBe("{\"names\": " + expected + "}");
    }

    [Fact]
    public async Task A_template_inside_a_list_item_is_expanded()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);

        // Act
        var json = await TemplateRun.Expand(store, People, "servers:\n  - name: a\n    members:\n      each:\n        from: {file: rows.yaml#rows}\n        as: \"{id}\"\n  - name: b\n");

        // Assert
        json.ShouldBe("{\"servers\": [{\"name\": \"a\", \"members\": [\"r\"]}, {\"name\": \"b\"}]}");
    }

    [Theory]
    [InlineData(4096, true)]
    [InlineData(4097, false)]
    public async Task A_template_text_is_at_most_4096_characters(int length, bool allowed)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", Rows);

        // Act
        Func<Task<string>> expand = async () => await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id}" + new string('x', length - 1) + "\"\n");

        // Assert
        if (allowed)
        {
            var json = await expand();
            json.Length.ShouldBeGreaterThan(length);
        }
        else
        {
            var exception = await expand.ShouldThrow<FormatException>();
            exception.Message.ShouldBe("A template text is too long.");
        }
    }

    [Fact]
    public async Task A_source_with_one_row_that_is_not_a_mapping_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {id: r}\n  - plain\n");

        // Act
        Func<Task> expand = async () => await TemplateRun.Expand(store, People, "names:\n  each:\n    from: {file: rows.yaml#rows}\n    as: \"{id}\"\n");

        // Assert
        var exception = await expand.ShouldThrow<FormatException>();
        exception.Message.ShouldStartWith("A source must name a list of at most 10000 mappings.", StringComparison.Ordinal);
    }
}
