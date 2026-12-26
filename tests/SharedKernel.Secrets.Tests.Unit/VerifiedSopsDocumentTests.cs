using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that a document is read once, without links, and only with exactly the recipients of its rule.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class VerifiedSopsDocumentTests
{
    private const string Marker = "synthetic-private-value";

    [Fact]
    public async Task A_document_for_exactly_the_rules_recipients_is_returned_byte_for_byte()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var expected = await File.ReadAllBytesAsync(repository.PathOf(VerifiedDocumentScenario.Document), TestContext.Current.CancellationToken);

        // Act
        var result = await repository.Read();

        // Assert
        var document = result.ShouldBeSuccess();
        document.Ciphertext.ToArray().ShouldBe(expected);
        document.Format.ShouldBe(SopsFormat.Json);
        document.File.Value.ShouldBe(VerifiedDocumentScenario.Document);
    }

    [Theory]
    [InlineData("missing recipient " + TestRecipients.Second, TestRecipients.First)]
    [InlineData("unexpected recipient " + TestRecipients.Third, TestRecipients.First, TestRecipients.Second, TestRecipients.Third)]
    [InlineData("unexpected recipient " + TestRecipients.Third, TestRecipients.First, TestRecipients.Third)]
    public async Task Any_other_recipient_set_is_refused_and_names_the_difference(string difference, params string[] recipients)
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Holding(recipients);

        // Act
        var result = await repository.Read();

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain(difference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recipient_added_to_both_rule_and_document_is_found_only_by_trusted_rules()
    {
        // Arrange
        using var trusted = VerifiedDocumentScenario.Exact();
        using var changed = VerifiedDocumentScenario.WithAddedRecipient();

        // Act
        var ownRule = await changed.Read();
        var trustedRule = await changed.ReadWithRulesOf(trusted);
        var unchanged = await trusted.ReadWithRulesOf(trusted);

        // Assert
        ownRule.ShouldBeSuccess();
        trustedRule.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("unexpected recipient " + TestRecipients.Third, StringComparison.Ordinal);
        unchanged.ShouldBeSuccess();
    }

    [Fact]
    public async Task A_yaml_document_is_accepted_only_with_exactly_the_rules_recipients()
    {
        // Arrange
        using var exact = VerifiedDocumentScenario.WithYaml(TestRecipients.First, TestRecipients.Second);
        using var missing = VerifiedDocumentScenario.WithYaml(TestRecipients.First);
        using var extra = VerifiedDocumentScenario.WithYaml(TestRecipients.First, TestRecipients.Second, TestRecipients.Third);

        // Act
        var accepted = await exact.Read(VerifiedDocumentScenario.YamlDocument);
        var withoutOne = await missing.Read(VerifiedDocumentScenario.YamlDocument);
        var withOneMore = await extra.Read(VerifiedDocumentScenario.YamlDocument);

        // Assert
        accepted.ShouldBeSuccess().Format.ShouldBe(SopsFormat.Yaml);
        withoutOne.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("missing recipient " + TestRecipients.Second, StringComparison.Ordinal);
        withOneMore.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("unexpected recipient " + TestRecipients.Third, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_left_in_clear_is_refused_and_not_repeated()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        repository.Write(VerifiedDocumentScenario.Document, SopsSamples.Json([TestRecipients.First, TestRecipients.Second], dataMembers: $",\"token\":\"{Marker}\""));

        // Act
        var result = await repository.Read();

        // Assert
        var detail = result.ErrorDetails.ShouldNotBeNull().Detail;
        detail.ShouldContain("1 value is not encrypted", StringComparison.Ordinal);
        detail.ShouldNotContain(Marker, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeated_member_in_the_encrypted_document_is_refused_and_not_repeated()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var member = $",\"{Marker}\":\"{SopsSamples.Encrypted}\"";
        repository.Write(VerifiedDocumentScenario.Document, SopsSamples.Json([TestRecipients.First, TestRecipients.Second], dataMembers: member + member));

        // Act
        var result = await repository.Read();

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe($"{VerifiedDocumentScenario.Document}: The SOPS metadata is not valid.");
    }

    [Fact]
    public async Task A_document_without_a_rule_or_a_configuration_is_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        repository.Write("other/app.sops.json", SopsSamples.Json([TestRecipients.First, TestRecipients.Second]));

        // Act
        var uncovered = await repository.Read("other/app.sops.json");
        File.Delete(repository.PathOf(".config/sharedkernel-secrets.json"));
        var unconfigured = await repository.Read();

        // Assert
        uncovered.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("other/app.sops.json: No creation rule matches this file.");
        unconfigured.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("sharedkernel-secrets.json", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_configuration_that_cannot_be_read_and_a_relative_root_are_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        var configuration = repository.PathOf(".config/sharedkernel-secrets.json");
        File.Delete(configuration);
        Directory.CreateDirectory(configuration);

        // Act
        var unreadable = await repository.Read();
        var relative = async () => await VerifiedSopsDocument.Read("repository", TestRecipients.File(VerifiedDocumentScenario.Document), 1, TestContext.Current.CancellationToken);

        // Assert
        unreadable.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe(".config/sharedkernel-secrets.json: The file cannot be read.");
        var refusal = await relative.ShouldThrow<ArgumentException>();
        refusal.ParamName.ShouldBe("root");
    }

    [SymbolicLinkFact]
    public async Task A_link_to_the_document_or_to_its_directory_is_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        File.CreateSymbolicLink(repository.PathOf("secrets/alias.sops.json"), repository.PathOf(VerifiedDocumentScenario.Document));
        Directory.Move(repository.PathOf("secrets"), repository.PathOf("elsewhere"));
        Directory.CreateSymbolicLink(repository.PathOf("secrets"), repository.PathOf("elsewhere"));

        // Act
        var throughDirectory = await repository.Read();
        Directory.Delete(repository.PathOf("secrets"));
        Directory.Move(repository.PathOf("elsewhere"), repository.PathOf("secrets"));
        var link = await repository.Read("secrets/alias.sops.json");
        var original = await repository.Read();

        // Assert
        throughDirectory.IsFailure.ShouldBeTrue();
        link.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("without symbolic links", StringComparison.Ordinal);
        original.ShouldBeSuccess();
    }

    [Fact(SkipType = typeof(FifoProbe), SkipUnless = nameof(FifoProbe.CanCreateFifo), Skip = FifoProbe.UnavailableReason)]
    public async Task A_named_pipe_is_refused_without_waiting_for_a_writer()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        await FifoProbe.Create(repository.PathOf("secrets/pipe.sops.json"), TestContext.Current.CancellationToken);

        // Act
        var result = await repository.Read("secrets/pipe.sops.json").WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("regular file", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_an_empty_and_an_oversized_document_are_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        repository.Write("secrets/empty.sops.json", string.Empty);
        var length = (int)new FileInfo(repository.PathOf(VerifiedDocumentScenario.Document)).Length;

        // Act
        var missing = await repository.Read("secrets/absent.sops.json");
        var empty = await repository.Read("secrets/empty.sops.json");
        var oversized = await repository.Read(maxBytes: length - 1);
        var exact = await repository.Read(maxBytes: length);

        // Assert
        missing.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("does not exist", StringComparison.Ordinal);
        empty.IsFailure.ShouldBeTrue();
        oversized.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain($"larger than {length - 1} bytes", StringComparison.Ordinal);
        exact.ShouldBeSuccess();
    }

    [Fact]
    public async Task Undecodable_text_and_a_format_without_readable_recipients_are_refused()
    {
        // Arrange
        using var repository = VerifiedDocumentScenario.Exact();
        await File.WriteAllBytesAsync(repository.PathOf("secrets/bytes.sops.json"), [(byte)'{', 0xFF, (byte)'}'], TestContext.Current.CancellationToken);
        repository.Write("secrets/app.sops.env", "KEY=" + Marker);

        // Act
        var bytes = await repository.Read("secrets/bytes.sops.json");
        var dotenv = await repository.Read("secrets/app.sops.env");

        // Assert
        bytes.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("UTF-8", StringComparison.Ordinal);
        dotenv.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("secrets/app.sops.env: Only YAML and JSON SOPS files have readable recipients.");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"a\":{\"x\":1},\"b\":{\"x\":2},\"c\":[{\"x\":1},{\"x\":2}]}")]
    [InlineData("{\"a\":{\"Token\":1},\"b\":{\"token\":2}}")]
    public void A_JSON_object_with_distinct_names_in_every_object_is_accepted(string json)
    {
        // Act
        var problem = JsonMemberNames.Problem(Encoding.UTF8.GetBytes(json));

        // Assert
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData("{\"a\":1,\"a\":1}")]
    [InlineData("{\"a\":1,\"\\u0061\":1}")]
    [InlineData("{\"Token\":1,\"token\":2}")]
    [InlineData("{\"a\":[{\"b\":{\"x\":1,\"x\":2}}]}")]
    [InlineData("{\"\\ud800\":1}")]
    [InlineData("[]")]
    [InlineData("{\"a\":1} {}")]
    [InlineData("{\"a\":")]
    [InlineData("")]
    public void Anything_but_a_JSON_object_with_distinct_names_is_refused(string json)
    {
        // Act
        var problem = JsonMemberNames.Problem(Encoding.UTF8.GetBytes(json));

        // Assert
        problem.ShouldBe("The decrypted document is not a JSON object with distinct member names.");
    }

    [Theory]
    [InlineData(64, null)]
    [InlineData(65, "The decrypted document nests objects and arrays more than 64 levels deep, so its member names are not checked.")]
    [InlineData(200, "The decrypted document nests objects and arrays more than 64 levels deep, so its member names are not checked.")]
    public void JSON_that_is_nested_deeper_than_the_limit_has_its_own_message(int levels, string? expected)
    {
        // Arrange
        var json = "{\"a\":" + new string('[', levels - 1) + new string(']', levels - 1) + "}";

        // Act
        var problem = JsonMemberNames.Problem(Encoding.UTF8.GetBytes(json));

        // Assert
        problem.ShouldBe(expected);
    }
}
