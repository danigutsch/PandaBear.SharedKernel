using System.Text;

namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>Tests that the adapter sets one value without putting it in an argument, and with the real sops that the rest of the document is kept.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ProcessSopsToolSetValueTests
{
    private const string Sops = "/usr/local/bin/sops";
    private const string AllSkip = "age, age-keygen, and sops are not all installed.";

    private static readonly AgeIdentityRef Identity = AgeIdentityRef.Create("/keys/id.txt").ShouldBeSuccess();

    [Fact]
    public async Task SetValue_sends_the_value_as_a_JSON_string_on_standard_input_and_only_the_key_path_as_an_argument()
    {
        // Arrange
        var document = Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First]));
        string? copied = null;
        var runner = new FakeToolRunner(request =>
        {
            copied = File.ReadAllText(request.Arguments[^2]);
            File.WriteAllText(request.Arguments[^2], "updated: document\n");
            return FakeToolRunner.Result(0, string.Empty);
        });
        var reference = SecretRef.Create("secrets/app.sops.yaml#db.password").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner), Sops).SetValue(document, SopsFormat.Yaml, Identity, reference, "p\"w\\ é\n"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess().ShouldBe("updated: document\n");
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["--config", "/dev/null", "set", "--value-stdin", "--input-type", "yaml", "--output-type", "yaml", Path.Combine(request.WorkingDirectory!, "document.sops.yaml"), "[\"db\"][\"password\"]"]);
        request.Arguments.ShouldNotContain(static argument => argument.Contains("p\\\"w", StringComparison.Ordinal));
        request.Environment["SOPS_AGE_KEY_FILE"].ShouldBe(Identity.Path);
        Encoding.UTF8.GetString(runner.Inputs.ShouldHaveSingleItem()).ShouldBe("\"p\\u0022w\\\\ \\u00E9\\n\"");
        copied.ShouldBe(Encoding.UTF8.GetString(document));
        Directory.Exists(request.WorkingDirectory).ShouldBeFalse();
    }

    [Fact]
    public async Task SetValue_uses_the_JSON_types_for_JSON()
    {
        // Arrange
        var runner = FakeToolRunner.Succeeding();
        var reference = SecretRef.Create("app.sops.json#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Json([TestRecipients.First])), SopsFormat.Json, Identity, reference, "x"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess();
        runner.Requests.ShouldHaveSingleItem().Arguments.ShouldBe(["--config", "/dev/null", "set", "--value-stdin", "--input-type", "json", "--output-type", "json", Path.Combine(runner.Requests[0].WorkingDirectory!, "document.sops.json"), "[\"token\"]"]);
    }

    [Fact]
    public async Task SetValue_reports_a_failed_run_in_one_line_without_the_value()
    {
        // Arrange
        var runner = FakeToolRunner.Failing(1, "unknown flag: --value-stdin\n");
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, "fixture-value"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails!.Detail.ShouldNotContain("fixture-value", StringComparison.Ordinal);
        result.ErrorDetails.Detail.ShouldContain("unknown flag", StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetValue_zeroes_the_standard_input_that_held_the_value_when_it_returns()
    {
        // Arrange
        var runner = FakeToolRunner.Succeeding();
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, "fixture-value"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var input = runner.Requests.ShouldHaveSingleItem().StandardInput.ToArray();
        input.ShouldNotBeEmpty();
        input.All(static b => b == 0).ShouldBeTrue();
    }

    [Fact]
    public async Task SetValue_refuses_a_value_that_is_not_text_without_starting_sops()
    {
        // Arrange
        var runner = FakeToolRunner.Succeeding();
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, new byte[] { 0xFF, 0xFE }, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task SetValue_refuses_null_arguments()
    {
        // Arrange
        var tool = new ProcessSopsTool(FakeToolRunner.Succeeding(), Sops);
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();
        var document = Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First]));
        var token = TestContext.Current.CancellationToken;
        var calls = new Func<Task>[]
        {
            async () => await tool.SetValue(document, SopsFormat.Yaml, null!, reference, "x"u8.ToArray(), token),
            async () => await tool.SetValue(document, SopsFormat.Yaml, Identity, null!, "x"u8.ToArray(), token),
        };

        // Act and Assert
        foreach (var call in calls)
        {
            await call.ShouldThrow<ArgumentNullException>();
        }
    }

    [Fact(SkipType = typeof(RealTools), SkipUnless = nameof(RealTools.AllAvailable), Skip = AllSkip)]
    public async Task A_real_set_replaces_or_adds_one_key_and_keeps_the_rest_and_the_recipients()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var (identity, recipient) = await RealTools.NewKey(directory.Path, "a.txt", token);
        var recipients = AgeRecipientSet.Create([recipient]).ShouldBeSuccess();
        var sops = RealTools.Sops();
        var encrypted = await sops.Encrypt(SopsFormat.Yaml, recipients, "db:\n  password: old\n  user: kept\nother: kept too\n"u8.ToArray(), token);
        var original = encrypted.ShouldBeSuccess();

        // Act
        var replacement = await sops.SetValue(Encoding.UTF8.GetBytes(original), SopsFormat.Yaml, identity, SecretRef.Create("app.sops.yaml#db.password").ShouldBeSuccess(), "new \"value\" é"u8.ToArray(), token);
        var addition = await sops.SetValue(Encoding.UTF8.GetBytes(replacement.ShouldBeSuccess()), SopsFormat.Yaml, identity, SecretRef.Create("app.sops.yaml#fresh.token").ShouldBeSuccess(), "created"u8.ToArray(), token);
        var added = addition.ShouldBeSuccess();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "app.sops.yaml"), added, token);
        var holders = SopsMetadataReader.Read(added, SopsFormat.Yaml).ShouldBeSuccess();

        // Assert
        added.ShouldNotContain("new \"value\"", StringComparison.Ordinal);
        holders.Age.Select(static item => item.Value).ShouldBe([recipient.Value]);
        foreach (var (key, expected) in new[] { ("db.password", "new \"value\" é"), ("db.user", "kept"), ("other", "kept too"), ("fresh.token", "created") })
        {
            var decrypted = await sops.DecryptValue(directory.Path, SecretRef.Create("app.sops.yaml#" + key).ShouldBeSuccess(), identity, token);
            using var value = decrypted.ShouldBeSuccess();
            value.RevealUtf8().ShouldBe(expected);
        }
    }

    [Theory]
    [InlineData("sops 3.10.2 (latest)\n")]
    [InlineData("sops 2.0.0\n")]
    [InlineData("sops unknown\n")]
    [InlineData("")]
    public async Task SetValue_refuses_a_sops_that_is_older_than_3_11_or_does_not_say_its_version_and_changes_nothing(string version)
    {
        // Arrange
        var runner = FakeToolRunner.Succeeding();
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(new VersionAnsweringRunner(runner, version), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, "x"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails!.Detail.ShouldBe("Setting a value needs sops 3.11.0 or newer, the first release whose set reads a value from standard input.");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task SetValue_accepts_exactly_3_11_0_and_asks_for_the_version_without_the_network_check()
    {
        // Arrange
        var queries = new List<ToolRequest>();
        var runner = new FakeToolRunner(request =>
        {
            queries.Add(request);
            return request.Arguments.Contains("--version") ? FakeToolRunner.Result(0, "sops 3.11.0\n") : FakeToolRunner.Result(0, string.Empty);
        });
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(runner, Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, "x"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        queries[0].Arguments.ShouldBe(["--config", "/dev/null", "--disable-version-check", "--version"]);
    }

    [Fact]
    public async Task SetValue_refuses_when_the_version_query_itself_fails()
    {
        // Arrange
        var reference = SecretRef.Create("app.sops.yaml#token").ShouldBeSuccess();

        // Act
        var result = await new ProcessSopsTool(FakeToolRunner.Failing(1, "boom"), Sops).SetValue(Encoding.UTF8.GetBytes(SopsSamples.Yaml([TestRecipients.First])), SopsFormat.Yaml, Identity, reference, "x"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        result.ErrorDetails!.Detail.ShouldBe("sops did not report its version.");
    }
}
