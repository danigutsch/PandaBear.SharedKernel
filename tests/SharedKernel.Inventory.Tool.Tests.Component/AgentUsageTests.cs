using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that harnesses with different metric and label names report in one shape, and that missing evidence never reads as no usage.</summary>
public sealed class AgentUsageTests
{
    private const string Caching = """
        [{"metric":{"agent_name":"reviewer","model":"model-a","type":"input"},"value":[1,"10"]},
         {"metric":{"agent_name":"reviewer","model":"model-a","type":"output"},"value":[1,"100"]},
         {"metric":{"agent_name":"reviewer","model":"model-a","type":"cacheRead"},"value":[1,"5000"]},
         {"metric":{"agent_name":"reviewer","model":"model-a","type":"cacheCreation"},"value":[1,"70"]},
         {"metric":{"agent_name":"reviewer","model":"model-a","type":"surprise"},"value":[1,"999999"]}]
        """;

    private const string Plain = """
        [{"metric":{"gen_ai_agent_name":"build","gen_ai_request_model":"model-b","gen_ai_token_type":"input"},"value":[1,"20"]},
         {"metric":{"gen_ai_agent_name":"build","gen_ai_request_model":"model-b","gen_ai_token_type":"output"},"value":[1,"300"]}]
        """;

    /// <summary>The sample's entry that tells token kinds apart by a label, from its counter to its end.</summary>
    private const string LabelForm = """
            metric: gen_ai_client_token_usage_total
            function: increase   # cumulative temporality: each stored sample is a running total
            labels:
              model: gen_ai_request_model
              agent: gen_ai_agent_name
              tokenType: gen_ai_token_type
            tokenTypes:
              input: input
              output: output
        """;

    /// <summary>The same entry with one counter for each token kind.</summary>
    private const string MetricForm = """
            function: increase
            labels:
              model: gen_ai_request_model
              agent: gen_ai_agent_name
            metrics:
              input: gen_ai_client_inference_usage_input_tokens_total
              output: gen_ai_client_inference_usage_output_tokens_total
              cacheRead: gen_ai_client_inference_usage_cache_read_input_tokens_total
              cacheWrite: gen_ai_client_inference_usage_cache_write_input_tokens_total
        """;

    /// <summary>The counters <see cref="MetricForm"/> declares, as the text that follows <c>metrics:</c>.</summary>
    private const string Counters = "\n      input: gen_ai_client_inference_usage_input_tokens_total\n      output: gen_ai_client_inference_usage_output_tokens_total\n"
        + "      cacheRead: gen_ai_client_inference_usage_cache_read_input_tokens_total\n      cacheWrite: gen_ai_client_inference_usage_cache_write_input_tokens_total";

    private const string PerKind = """
        [{"metric":{"__name__":"gen_ai_client_inference_usage_input_tokens_total","gen_ai_agent_name":"build","gen_ai_request_model":"model-b"},"value":[1,"20"]},
         {"metric":{"__name__":"gen_ai_client_inference_usage_output_tokens_total","gen_ai_agent_name":"build","gen_ai_request_model":"model-b"},"value":[1,"300"]},
         {"metric":{"__name__":"gen_ai_client_inference_usage_cache_read_input_tokens_total","gen_ai_agent_name":"build","gen_ai_request_model":"model-b"},"value":[1,"4000"]},
         {"metric":{"__name__":"gen_ai_client_inference_usage_cache_write_input_tokens_total","gen_ai_agent_name":"build","gen_ai_request_model":"model-b"},"value":[1,"50"]}]
        """;

    [Fact]
    public async Task Two_harnesses_with_different_label_names_report_in_one_table_by_output()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, Caching);
        f.Series(AgentUsageFixture.PlainMetric, Plain);

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""
            harness      agent     model    input  output  cacheRead  cacheWrite  output share
            opencode     build     model-b     20     300          -           -         75.0%
            claude-code  reviewer  model-a     10     100       5000          70         25.0%

            """.ReplaceLineEndings("\n"));
        f.Queries.ShouldBe([
            "sum by (agent_name, query_source, model, type) (sum_over_time(claude_code_token_usage_tokens_total[7d]))",
            "sum by (gen_ai_agent_name, gen_ai_request_model, gen_ai_token_type) (increase(gen_ai_client_token_usage_total[7d]))"
        ]);
    }

    [Fact]
    public async Task JSON_holds_the_rows_and_names_the_harness_without_data()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.PlainMetric, Plain);

        // Act
        var result = await f.Run(["--json", "--window", "12h"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        var expected = JsonNode.Parse("""
            {"window":"12h",
             "rows":[{"harness":"opencode","agent":"build","model":"model-b","input":20,"output":300,"cacheRead":null,"cacheWrite":null}],
             "noData":["claude-code"],"undeclaredTokenTypes":[]}
            """);
        var matches = JsonNode.DeepEquals(JsonNode.Parse(result.Output), expected);
        matches.ShouldBeTrue(result.Output);
        f.Queries[0].ShouldContain("[12h]", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"model":"model-a","type":"output"}""")]
    [InlineData("""{"agent_name":"","model":"model-a","type":"output"}""")]
    public async Task A_series_without_an_agent_is_the_main_session(string labels)
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, "[{\"metric\":" + labels + ",\"value\":[1,\"100\"]}]");

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldContain("claude-code  (main)  model-a", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sum_over_time")]
    [InlineData("increase")]
    [InlineData("increase_pure")]
    public async Task The_declared_rollup_is_the_one_the_store_is_asked_for(string function)
    {
        // Arrange
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], "function: increase", "function: " + function);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        f.Queries[1].ShouldContain($"({function}(gen_ai_client_token_usage_total[7d]))", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Series_without_an_agent_are_told_apart_by_their_source()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, """
            [{"metric":{"query_source":"main","model":"model-a","type":"output"},"value":[1,"100"]},
             {"metric":{"query_source":"auxiliary","model":"model-a","type":"output"},"value":[1,"60"]}]
            """);

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""
            harness      agent        model    input  output  cacheRead  cacheWrite  output share
            claude-code  (main)       model-a      -     100          -           -         62.5%
            claude-code  (auxiliary)  model-a      -      60          -           -         37.5%
            opencode: no data in window

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_series_with_an_agent_ignores_its_source()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, """
            [{"metric":{"agent_name":"reviewer","query_source":"subagent","model":"model-a","type":"output"},"value":[1,"100"]},
             {"metric":{"agent_name":"reviewer","query_source":"auxiliary","model":"model-a","type":"output"},"value":[1,"60"]}]
            """);

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""
            harness      agent     model    input  output  cacheRead  cacheWrite  output share
            claude-code  reviewer  model-a      -     160          -           -        100.0%
            opencode: no data in window

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_harness_without_an_agent_label_is_asked_and_reported_without_one()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.PlainMetric, Plain);

        // Act
        var result = await f.Run([], "      agent: gen_ai_agent_name\n", "");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldContain("opencode  (main)  model-b", StringComparison.Ordinal);
        f.Queries[1].ShouldStartWith("sum by (gen_ai_request_model, gen_ai_token_type) (", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_harness_without_series_is_named_as_having_no_data_and_gets_no_row()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, Caching);

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        var line = result.Output.Split('\n').Where(static text => text.StartsWith("opencode", StringComparison.Ordinal)).ShouldHaveSingleItem();
        line.ShouldBe("opencode: no data in window");
    }

    [Fact]
    public async Task A_harness_whose_token_types_are_all_undeclared_is_not_reported_as_having_no_data()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.PlainMetric, """[{"metric":{"gen_ai_token_type":"reasoning"},"value":[1,"5"]}]""");

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("claude-code: no data in window\nopencode: data in window, but none of its token types is declared\n");
    }

    [Fact]
    public async Task Names_from_the_store_are_escaped_before_they_are_printed()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.CachingMetric, """[{"metric":{"agent_name":"a\u001b[2J","model":"m\nopencode: fake","type":"output"},"value":[1,"1"]}]""");

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldContain("a\\u001B[2J  m\\u000Aopencode: fake", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("metric: gen_ai_client_token_usage_total", "metric: \"up[1d])) or (up\"")]
    [InlineData("metric: gen_ai_client_token_usage_total", "metric: 1up")]
    [InlineData("function: increase", "function: \"sum(increase\"")]
    [InlineData("function: increase", "function: rate")]
    [InlineData("    function: increase ", "    #")]
    [InlineData("model: gen_ai_request_model", "model: \"model) (up) #\"")]
    [InlineData("agent: gen_ai_agent_name", "agent: \"a,b\"")]
    [InlineData("source: query_source", "source: \"a) (up) #\"")]
    [InlineData("tokenType: gen_ai_token_type", "tokenType: gen_ai.token.type")]
    [InlineData("cacheCreation: cacheWrite", "cacheCreation: surprise")]
    [InlineData("name: opencode", "name: claude-code")]
    [InlineData("name: opencode", "name: opencode\n    surprise: 1")]
    [InlineData("metricsUrl: http://metrics", "metricsUrl: http://user:pw@metrics")]
    [InlineData("version: 1", "version: 2")]
    public async Task An_invalid_declaration_is_refused_without_a_query(string from, string to)
    {
        // Arrange
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], from, to);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid agent usage declaration");
        result.Output.ShouldBeEmpty();
        f.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_harness_with_one_counter_for_each_token_kind_reports_in_the_same_table()
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series("gen_ai_client_inference_usage_input_tokens_total", PerKind);

        // Act
        var result = await f.Run([], LabelForm, MetricForm);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""
            harness   agent  model    input  output  cacheRead  cacheWrite  output share
            opencode  build  model-b     20     300       4000          50        100.0%
            claude-code: no data in window

            """.ReplaceLineEndings("\n"));
        f.Queries[1].ShouldBe("sum by (gen_ai_agent_name, gen_ai_request_model, __name__) (increase({__name__=~\"gen_ai_client_inference_usage_input_tokens_total|"
            + "gen_ai_client_inference_usage_output_tokens_total|gen_ai_client_inference_usage_cache_read_input_tokens_total|"
            + "gen_ai_client_inference_usage_cache_write_input_tokens_total\"}[7d]) keep_metric_names)");
    }

    [Theory]
    [InlineData(true, "    function: increase", "    metric: gen_ai_client_token_usage_total\n    function: increase")]
    [InlineData(true, "    function: increase", "    tokenTypes:\n      input: input\n    function: increase")]
    [InlineData(false, "    metric: gen_ai_client_token_usage_total\n", "")]
    [InlineData(false, "\n    tokenTypes:\n      input: input\n      output: output", "")]
    public async Task A_harness_that_mixes_the_two_ways_to_tell_token_kinds_apart_is_refused_without_a_query(bool perKind, string from, string to)
    {
        // Arrange
        using var f = new AgentUsageFixture();
        var form = perKind ? MetricForm : LabelForm;
        form.ShouldContain(from, StringComparison.Ordinal);

        // Act
        var result = await f.Run([], LabelForm, form.Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid agent usage declaration: A harness declares either metric and tokenTypes, or metrics.");
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("      input: gen_ai_client_inference_usage_input_tokens_total\n", "      reasoning: gen_ai_client_inference_usage_input_tokens_total\n", "metrics must give each of")]
    [InlineData("input: gen_ai_client_inference_usage_input_tokens_total", "input: \"up|.+\"", "metrics.input must be an identifier")]
    [InlineData("input: gen_ai_client_inference_usage_input_tokens_total", "input: gen_ai.client.inference.usage.input_tokens", "metrics.input must be an identifier")]
    [InlineData("input: gen_ai_client_inference_usage_input_tokens_total", "input: gen_ai_client_inference_usage_output_tokens_total", "metrics must give each of")]
    [InlineData(Counters, " {}", "metrics must name at least one counter.")]
    public async Task An_invalid_counter_for_a_token_kind_is_refused_without_a_query(string from, string to, string reason)
    {
        // Arrange
        using var f = new AgentUsageFixture();
        MetricForm.ShouldContain(from, StringComparison.Ordinal);

        // Act
        var result = await f.Run([], LabelForm, MetricForm.Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid agent usage declaration: " + reason);
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(LabelForm, "(increase(gen_ai_client_token_usage_total{service_name=\"build-1.example\"}[7d]))")]
    [InlineData(MetricForm, "gen_ai_client_inference_usage_cache_write_input_tokens_total\",service_name=\"build-1.example\"}[7d]) keep_metric_names)")]
    public async Task Declared_label_values_narrow_the_series_a_harness_is_asked_for(string form, string asked)
    {
        // Arrange
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], LabelForm, form + "\n    match:\n      service_name: build-1.example");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        f.Queries[1].ShouldEndWith(asked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\n      service_name: \"a\\\"} or up{b=\\\"c\"", "match must map label names")]
    [InlineData("\n      service_name: \"a b\"", "match must map label names")]
    [InlineData("\n      service_name: \"\"", "Invalid site declaration field.")]
    [InlineData("\n      \"a,b\": c", "match must map label names")]
    [InlineData("\n      service.name: c", "match must map label names")]
    [InlineData(" {}", "match must name at least one label.")]
    public async Task A_label_value_that_could_reshape_the_query_is_refused_without_a_query(string match, string reason)
    {
        // Arrange
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], LabelForm, LabelForm + "\n    match:" + match);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid agent usage declaration: " + reason);
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("--window", "7")]
    [InlineData("--window", "7y")]
    [InlineData("--window", "0d")]
    [InlineData("--window", "7d]) or up[1d")]
    [InlineData("--timeout", "0")]
    public async Task An_invalid_option_is_refused_without_a_query(string option, string value)
    {
        // Arrange
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([option, value]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "REJECTED: give a window such as 7d");
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true, "UNPROVEN: claude-code")]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, "UNPROVEN: claude-code")]
    [InlineData(HttpStatusCode.UnprocessableEntity, false, "REJECTED: claude-code")]
    public async Task A_store_that_does_not_answer_is_never_an_empty_report(HttpStatusCode status, bool fault, string error)
    {
        // Arrange
        using var f = new AgentUsageFixture { Status = status, Fault = fault };

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, error);
        result.Output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"oops":1}""")]
    [InlineData("""[{"metric":{"type":"output"},"value":[1,"NaN"]}]""")]
    [InlineData("""[{"metric":{"type":"output"},"value":[1,"-5"]}]""")]
    [InlineData("""[{"metric":{"type":"output"},"value":[1]}]""")]
    [InlineData("""[{"value":[1,"5"]}]""")]
    public async Task A_result_that_is_not_token_counts_is_unproven(string series)
    {
        // Arrange
        using var f = new AgentUsageFixture();
        f.Series(AgentUsageFixture.PlainMetric, series);

        // Act
        var result = await f.Run([]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "UNPROVEN: the native result did not have the expected shape.");
        result.Output.ShouldBeEmpty();
    }
}
