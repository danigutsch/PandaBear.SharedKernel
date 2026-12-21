namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that declared metrics store proofs are asked through the smoke commands, that each answer is judged on its own, and that nothing is proven by an empty answer.</summary>
public sealed class StoreProofTests
{
    [Fact]
    public async Task Every_declared_proof_passes_through_the_query_endpoint_with_the_bearer_and_only_reads()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        foreach (var name in new[] { "app-scraped", "exporter-login", "wrong-credential-refused" })
        {
            result.Output.ShouldContain($"OK store proof '{name}'", StringComparison.Ordinal);
        }

        f.Store.Requests.Select(static r => r.Query).ShouldBe([StoreProofSetup.Up, StoreProofSetup.Pg, StoreProofSetup.Refused]);
        f.Store.Requests.Select(static r => r.Method).Distinct().ShouldHaveSingleItem().ShouldBe("GET");
        f.Store.Requests.Select(static r => r.Authorization).Distinct().ShouldHaveSingleItem().ShouldBe("Bearer " + FakeStoreProofStore.Bearer);
        f.Forge.Requests.ShouldNotContain(static r => r.Path.Contains("api/v1/query", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_absent_section_asks_the_store_nothing_and_reads_no_store_credential()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var result = await f.Run();

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        f.Store.Requests.ShouldBeEmpty();
        result.Output.ShouldNotContain("store proof", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_comparison_names_the_proof_the_value_and_the_declared_failure()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Store.Vector(StoreProofSetup.Pg, "0");

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL store proof 'exporter-login': 1 of 1 series do not satisfy == 1 (first value 0): the exporter cannot log in to the database", StringComparison.Ordinal);
        result.Output.ShouldContain("OK store proof 'app-scraped'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_that_returns_no_series_is_a_failure_and_never_a_pass()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Store.Raw(StoreProofSetup.Refused, """{"status":"success","data":{"resultType":"vector","result":[]}}""");

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN store proof 'wrong-credential-refused': the query returned no series, so nothing is proven: the database accepted the wrong credential", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK store proof 'wrong-credential-refused'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_bearer_fails_every_proof_without_printing_it_and_the_right_one_passes()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Secrets["STORE_REF"] = "other-bearer-value";

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN store proof 'app-scraped': The metrics store answered HTTP 401.", StringComparison.Ordinal);
        result.Output.ShouldNotContain("other-bearer-value", StringComparison.Ordinal);
        f.Secrets["STORE_REF"] = FakeStoreProofStore.Bearer;
        var run = await f.Run(StoreProofSetup.Forgejo());
        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("CHANGE_ME")]
    [InlineData("two words")]
    public async Task A_missing_placeholder_or_unusable_bearer_runs_no_proof(string value)
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Secrets["STORE_REF"] = value;

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the store proofs were never run: the variable STORE_REF is not set, is a placeholder or is not a usable bearer credential", StringComparison.Ordinal);
        f.Store.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unreachable_store_is_asked_once_and_leaves_the_rest_unproven()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Store.Down = true;

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN store proof 'app-scraped': The metrics query could not be completed.", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN store proof 'exporter-login' was not asked", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN store proof 'wrong-credential-refused' was not asked", StringComparison.Ordinal);
        f.Store.Requests.ShouldHaveSingleItem();
        f.Store.Down = false;
        var run = await f.Run(StoreProofSetup.Forgejo());
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_store_that_does_not_answer_within_the_deadline_is_unproven()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.StoreHang = true;

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo(), "0.3");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN store proof 'app-scraped': The metrics query timed out.", StringComparison.Ordinal);
        result.Output.ShouldContain("was not asked: The metrics query timed out.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"status":"success","data":{"resultType":"scalar","result":[1700000000,"1"]}}""", "OK", 0)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"+Inf"]}]}}""", "FAIL", 1)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"NaN"]}]}}""", "FAIL", 1)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"1"]},{"metric":{},"value":[1,"0"]}]}}""", "FAIL", 1)]
    [InlineData("""{"status":"success","data":{"resultType":"matrix","result":[]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"abc"]}]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{}}]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,5]}]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":{}}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"result":[]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":[]}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector"}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1]}]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":"1"}]}}""", "UNPROVEN", 2)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"-Inf"]}]}}""", "FAIL", 1)]
    [InlineData("""{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"Inf"]}]}}""", "FAIL", 1)]
    [InlineData("""{"status":"success","data":{"resultType":"string","result":[1,"1"]}}""", "UNPROVEN", 2)]
    public async Task Only_a_vector_or_scalar_of_numbers_that_all_satisfy_the_comparison_passes(string body, string label, int exitCode)
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Store.Raw(StoreProofSetup.Up, body);

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo());

        // Assert
        result.Output.ShouldContain(label + " store proof 'app-scraped'", StringComparison.Ordinal);
        result.ExitCode.ShouldBe(exitCode);
    }

    [Theory]
    [InlineData("expect: 1")]
    [InlineData("expect: '~= 1'")]
    [InlineData("expect: '== one'")]
    [InlineData("expect: '== NaN'")]
    [InlineData("expect: '== Infinity'")]
    public async Task An_invalid_comparison_is_refused_before_any_credential_or_request(string expect)
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo(StoreProofSetup.Section.Replace("expect: \"== 1\"", expect, StringComparison.Ordinal)));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Forgejo smoke declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
        f.Store.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("store: https://metrics.test", "store: http://metrics.example.test")]
    [InlineData("store: https://metrics.test", "store: https://user@metrics.test")]
    [InlineData("store: https://metrics.test", "store: https://metrics.test/?x=1")]
    [InlineData("store: https://metrics.test", "store: https://metrics.test/#frag")]
    [InlineData("store: https://metrics.test", "store: ftp://metrics.test")]
    [InlineData("store: https://metrics.test", "store: file:///metrics")]
    [InlineData("bearerRef: STORE_REF", "bearerRef: TOKEN=abc")]
    [InlineData("bearerRef: STORE_REF", "token: STORE_REF")]
    [InlineData("name: app-scraped", "name: exporter-login")]
    [InlineData("name: app-scraped", "name: 'bad name'")]
    [InlineData("failure: the application is not scraped", "extra: 1\n      failure: x")]
    public async Task An_unsafe_or_ambiguous_section_is_refused_before_any_credential_or_request(string from, string to)
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo(StoreProofSetup.Section.Replace(from, to, StringComparison.Ordinal)));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Forgejo smoke declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task No_queries_too_many_queries_and_an_oversized_text_are_refused()
    {
        // Act
        using var f = StoreProofSetup.Healthy();
        var noQueries = await f.Run(StoreProofSetup.Forgejo("storeProofs:\n  store: https://metrics.test\n  queries: []"));

        // Assert
        noQueries.ExitCode.ShouldBe(2);
        var many = string.Concat(Enumerable.Range(0, 33).Select(static i => $"    - name: p{i}\n      query: 'up'\n      expect: '> 0'\n      failure: f\n"));
        var tooManyQueries = await f.Run(StoreProofSetup.Forgejo("storeProofs:\n  store: https://metrics.test\n  queries:\n" + many));
        tooManyQueries.ExitCode.ShouldBe(2);
        var long_ = new string('x', 301);
        var oversizedText = await f.Run(StoreProofSetup.Forgejo($"storeProofs:\n  store: https://metrics.test\n  queries:\n    - name: p\n      query: 'up'\n      expect: '> 0'\n      failure: {long_}"));
        oversizedText.ExitCode.ShouldBe(2);
        f.Store.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_open_store_needs_no_credential_and_a_base_path_is_kept()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();
        f.Store.RequireBearer = false;
        var section = StoreProofSetup.Section.Replace("  bearerRef: STORE_REF\n", string.Empty, StringComparison.Ordinal).Replace("https://metrics.test", "https://metrics.test/prometheus", StringComparison.Ordinal);

        // Act
        var result = await f.Run(StoreProofSetup.Forgejo(section));

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        f.Store.Requests.Select(static r => r.Authorization).Distinct().ShouldHaveSingleItem().ShouldBeNull();
    }

    [Fact]
    public async Task The_same_section_is_available_to_the_identity_provider_smoke_check()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Secrets["STORE_REF"] = FakeStoreProofStore.Bearer;
        f.Store.RequireBearer = true;
        f.Store.Vector(StoreProofSetup.Up, "1");
        f.Store.Vector(StoreProofSetup.Pg, "0");
        f.Store.Vector(StoreProofSetup.Refused, "2");

        // Act
        var result = await f.Run(StoreProofSetup.Authentik());

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("OK store proof 'app-scraped'", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL store proof 'exporter-login'", StringComparison.Ordinal);
        f.Store.Requests.Count.ShouldBe(3);
        f.Store.Vector(StoreProofSetup.Pg, "1");
        var run = await f.Run(StoreProofSetup.Authentik());
        run.ExitCode.ShouldBe(0);
        f.Store.Requests.Count.ShouldBe(6);
    }

    [Theory]
    [InlineData("==", 1, 1, true)]
    [InlineData("==", 1, 2, false)]
    [InlineData("!=", 1, 2, true)]
    [InlineData("!=", 1, 1, false)]
    [InlineData(">=", 1, 1, true)]
    [InlineData(">=", 1, 0, false)]
    [InlineData("<=", 1, 1, true)]
    [InlineData("<=", 1, 2, false)]
    [InlineData(">", 1, 2, true)]
    [InlineData(">", 1, 1, false)]
    [InlineData("<", 1, 0, true)]
    [InlineData("<", 1, 1, false)]
    public void Each_operator_holds_exactly_when_it_says(string op, double threshold, double sample, bool holds)
    {
        // Act, Assert
        StoreProofComparison.Parse($"{op} {threshold}").Holds(sample).ShouldBe(holds);
    }

    [Fact]
    public void Not_a_number_satisfies_no_comparison()
    {
        // Act, Assert
        foreach (var op in new[] { "==", "!=", ">=", "<=", ">", "<" })
        {
            StoreProofComparison.Parse($"{op} 1").Holds(double.NaN).ShouldBeFalse(op);
        }
    }

    [Fact]
    public async Task A_loopback_store_is_accepted_without_transport_security()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var loopback = await f.Run(StoreProofSetup.Forgejo(StoreProofSetup.Section.Replace("https://metrics.test", "http://127.0.0.1:9", StringComparison.Ordinal)));

        // Assert
        loopback.Output.ShouldNotContain("Invalid Forgejo smoke declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_oversized_query_is_refused()
    {
        // Arrange
        using var f = StoreProofSetup.Healthy();

        // Act
        var oversized = await f.Run(StoreProofSetup.Forgejo(StoreProofSetup.Section.Replace("count(refused)", new string('q', 2001), StringComparison.Ordinal)));

        // Assert
        oversized.ExitCode.ShouldBe(2);
        oversized.Output.ShouldContain("Invalid Forgejo smoke declaration", StringComparison.Ordinal);
    }
}
