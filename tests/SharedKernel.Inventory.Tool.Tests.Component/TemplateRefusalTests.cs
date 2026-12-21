namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a malformed template, or a roster that cannot be read, is refused and never half-applied.</summary>
public sealed class TemplateRefusalTests
{
    /// <summary>Gets a value indicating whether the platform lets a test create a symbolic link without a privilege.</summary>
    public static bool Unix => !OperatingSystem.IsWindows();

    private const string Head = "names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n";

    [Theory]
    [InlineData("    as: x\n    other: 1\n")]
    [InlineData("    where: {username: alice}\n")]
    [InlineData("    as: \"{nothing}\"\n")]
    [InlineData("    as: \"{username\"\n")]
    [InlineData("    as: \"username}\"\n")]
    [InlineData("    as: \"{username|lower}\"\n")]
    [InlineData("    as: \"{username|upper|upper}\"\n")]
    [InlineData("    as: \"{bad name}\"\n")]
    [InlineData("    as: \"{authentik_groups|upper}\"\n")]
    [InlineData("    as: \"x {authentik_groups}\"\n")]
    [InlineData("    as: !tagged \"{username}\"\n")]
    [InlineData("    as: \"{username}\"\n    where: not-a-condition\n")]
    [InlineData("    as: \"{username.deeper}\"\n")]
    [InlineData("    as: {\"\": x}\n")]
    [InlineData("    as: \"{username}\"\n    where: !tagged\n      username: alice\n")]
    [InlineData("    as: \"{username}\"\n    where: {username: {like: a}}\n")]
    [InlineData("    as: \"{username}\"\n    where: {username: {in: alice}}\n")]
    [InlineData("    as: \"{username}\"\n    where: {username: {in: [a], not: b}}\n")]
    [InlineData("    as: \"{username}\"\n    where: {\"\": 1}\n")]
    [InlineData("    as: \"{username}\"\n    where: {\"{nothing}\": 1}\n")]
    [InlineData("    as: \"{username}\"\n    with: not-a-mapping\n")]
    [InlineData("    as: \"{username}\"\n    with: {owner: {where: {username: alice}}}\n")]
    [InlineData("    as: \"{username}\"\n    with: {owner: {from: {secret: 'people.sops.yaml#people'}, where: {username: nobody}}}\n")]
    [InlineData("    as: \"{username}\"\n    with: {owner: {from: {secret: 'people.sops.yaml#people'}}}\n")]
    [InlineData("    as: \"{username}\"\n    with: {username: {from: {secret: 'people.sops.yaml#people'}, where: {username: alice}}}\n")]
    [InlineData("    as: {each: {from: {secret: 'people.sops.yaml#people'}, as: {each: {from: {secret: 'people.sops.yaml#people'}, as: {each: {from: {secret: 'people.sops.yaml#people'}, as: {each: {from: {secret: 'people.sops.yaml#people'}, as: x}}}}}}}}\n")]
    public async Task A_malformed_template_is_refused(string rest)
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, Head + rest);

        // Assert
        await expand.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("      secret: people.sops.yaml#people\n      file: devices.yaml\n")]
    [InlineData("      other: 1\n")]
    [InlineData("      secret: people.yaml#people\n")]
    [InlineData("      secret: people.sops.yaml\n")]
    [InlineData("      file: devices.yaml#ntfy_devices.name\n")]
    [InlineData("      file: devices.yaml#nothing\n")]
    [InlineData("      file: topics.yaml\n")]
    [InlineData("      secret: people.sops.yaml#people[0]\n")]
    public async Task A_malformed_source_is_refused(string source)
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n" + source + "    as: x\n");

        // Assert
        await expand.ShouldThrow<FormatException>();
    }

    [Fact]
    public async Task A_roster_that_is_not_a_list_of_mappings_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows: [a, b]\n");

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      file: rows.yaml#rows\n    as: x\n");

        // Assert
        await expand.ShouldThrow<FormatException>();
    }

    [Fact]
    public void A_template_without_a_store_is_refused_with_the_reason()
    {
        // Act
        Action expand = () => TemplateRun.JsonWithoutCustody(TemplateRun.Everyone);

        // Assert
        expand.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("A roster needs --credentials, whose directory is the site store.");
    }

    [Theory]
    [InlineData("      file: ../outside.yaml#rows\n", "A roster file is a relative path inside the site store.")]
    [InlineData("      file: /absolute.yaml#rows\n", "A roster file is a relative path inside the site store.")]
    [InlineData("      file: absent.yaml#rows\n", "A roster file cannot be read.")]
    [InlineData("      secret: absent.sops.yaml#people\n", "The roster absent.sops.yaml#people: A roster's encrypted file or key does not exist.")]
    [InlineData("      secret: people.sops.yaml#nothing\n", "The roster people.sops.yaml#nothing: A roster's encrypted file or key does not exist.")]
    public async Task A_roster_that_cannot_be_read_is_refused_with_a_fixed_reason(string source, string reason)
    {
        // Arrange
        using var store = new CustodyStore();
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n" + source + "    as: x\n");

        // Act
        var refusal = await expand.ShouldThrow<CustodyRefusalException>();

        // Assert
        refusal.Message.ShouldBe(reason);
    }

    [Fact]
    public async Task An_encrypted_roster_that_cannot_be_decrypted_is_refused_and_the_reason_names_no_path()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("broken.sops.yaml", FakeSopsTool.Unreadable + "\n");
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      secret: broken.sops.yaml#people\n    as: x\n");

        // Act
        var refusal = await expand.ShouldThrow<CustodyRefusalException>();

        // Assert
        refusal.Message.ShouldBe("The roster broken.sops.yaml#people: An encrypted file exists but cannot be decrypted with the supplied identity.");
        refusal.Message.ShouldNotContain(store.Root, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_not_text_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        await File.WriteAllBytesAsync(Path.Join(store.Root, "binary.yaml"), [0xFF, 0xFE, 0x00], TestContext.Current.CancellationToken);

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      file: binary.yaml#rows\n    as: x\n");

        // Assert
        var expandRefusal = await expand.ShouldThrow<CustodyRefusalException>();
        expandRefusal.Message.ShouldBe("A roster file cannot be read.");
    }

    [Fact]
    public async Task An_expansion_that_grows_beyond_the_limit_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {text: '" + new string('x', 3500) + "'}\n");
        var template = "list:\n  each:\n    from:\n      file: rows.yaml#rows\n    as:\n      a: \"{text}\"\n      b: \"{text}\"\n      c: \"{text}\"\n";

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, string.Concat(Enumerable.Range(0, 100).Select(index => template.Replace("list:", $"list{index}:", StringComparison.Ordinal))));

        // Assert
        await expand.ShouldThrow<FormatException>();
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Creating a symbolic link needs a privilege on Windows.")]
    public async Task A_roster_file_that_is_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("real.yaml", "rows:\n  - {a: 1}\n");
        File.CreateSymbolicLink(Path.Join(store.Root, "link.yaml"), Path.Join(store.Root, "real.yaml"));

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      file: link.yaml#rows\n    as: x\n");

        // Assert
        var expandRefusal = await expand.ShouldThrow<CustodyRefusalException>();
        expandRefusal.Message.ShouldBe("A roster file cannot be read.");
    }

    [Fact]
    public async Task A_roster_file_over_the_size_limit_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("big.yaml", "rows: []\n#" + new string('x', 1_048_600));

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      file: big.yaml#rows\n    as: x\n");

        // Assert
        var expandRefusal = await expand.ShouldThrow<CustodyRefusalException>();
        expandRefusal.Message.ShouldBe("A roster file is larger than 1 MiB.");
    }

    [Theory]
    [InlineData("rows:\n  - !tagged {a: 1}\n")]
    [InlineData("rows:\n  - {a: 1, a: 2}\n")]
    public async Task A_roster_row_with_a_tag_or_a_repeated_key_is_refused(string rows)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", rows);

        // Act
        Func<Task> expand = async () => await TemplateRun.Json(store, "names:\n  each:\n    from:\n      file: rows.yaml#rows\n    as: x\n");

        // Assert
        await expand.ShouldThrow<FormatException>();
    }
}
