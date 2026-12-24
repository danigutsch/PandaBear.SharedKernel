using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the usage lines of any harness reach the endpoint as running totals, and that a line is neither lost nor counted twice.</summary>
public sealed class AgentUsageExportTests
{
    private const string Input = "gen_ai.client.inference.usage.input_tokens";
    private const string First = """{"harness":"hermes","provider":"anthropic","model":"model-a","agent":"build","input":100,"output":20,"reasoningOutput":5,"cacheRead":70,"cacheWrite":10}""" + "\n";
    private const string Second = """{"harness":"hermes","provider":"anthropic","model":"model-a","agent":"build","input":1,"output":2}""" + "\n";
    private const string Other = """{"harness":"opencode","provider":"openai","model":"model-b","input":7,"output":3}""" + "\n";

    [Fact]
    public async Task The_lines_of_one_series_are_sent_as_one_running_total_for_each_token_counter()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + Second);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""{"exported":true,"lines":2,"series":1}""" + "\n");
        var totals = f.Sent().ToDictionary(static point => point.Metric, static point => point.Value, StringComparer.Ordinal);
        totals.ShouldBe(new Dictionary<string, long>(StringComparer.Ordinal)
        {
            [Input] = 101,
            ["gen_ai.client.inference.usage.output_tokens"] = 22,
            ["gen_ai.client.inference.usage.reasoning.output_tokens"] = 5,
            ["gen_ai.client.inference.usage.cache_read.input_tokens"] = 70,
            ["gen_ai.client.inference.usage.cache_write.input_tokens"] = 10
        });
    }

    [Fact]
    public async Task Every_point_is_a_cumulative_monotonic_token_sum_that_names_its_provider_model_and_agent()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        f.Sent().ShouldAllSatisfy(static point =>
        {
            point.Temporality.ShouldBe(2UL, "2 is cumulative in the OTLP aggregation temporality enumeration");
            point.Monotonic.ShouldBeTrue();
            point.Unit.ShouldBe("{token}");
            point.Service.ShouldBe("hermes");
            point.Attributes.ShouldBe(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["gen_ai.operation.name"] = "chat",
                ["gen_ai.provider.name"] = "anthropic",
                ["gen_ai.request.model"] = "model-a",
                ["gen_ai.agent.name"] = "build",
                ["gen_ai.token.modality"] = "unknown"
            });
        });
    }

    [Fact]
    public async Task The_request_is_one_protobuf_post_to_the_declared_address()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + Other);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        var request = f.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Address.ShouldBe(new Uri("http://metrics.example.test:8428/opentelemetry/v1/metrics"));
        request.ContentType.ShouldBe("application/x-protobuf");
    }

    [Fact]
    public async Task Each_harness_is_its_own_service_and_a_series_without_an_agent_has_no_agent_attribute()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + Other);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        var other = f.Sent().ShouldHaveSingleItem(static point => point.Service == "opencode" && point.Metric == Input);
        other.Value.ShouldBe(7);
        other.Attributes.Keys.ShouldNotContain("gen_ai.agent.name");
    }

    [Fact]
    public async Task A_later_run_sends_the_new_total_with_the_start_time_and_instance_of_the_first()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);
        await f.Run();
        var before = f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input);
        f.Clock.Now += TimeSpan.FromMinutes(1);
        f.Append(Second);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        var after = f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input);
        after.Value.ShouldBe(101);
        after.Start.ShouldBe(before.Start, "a new start time would tell the store that the counter was reset");
        after.Instance.ShouldBe(before.Instance);
        after.Time.ShouldBe(before.Time + 60_000_000_000UL);
        before.Start.ShouldBe(before.Time, "the first point starts when the totals were created");
    }

    [Fact]
    public async Task A_run_without_new_lines_sends_the_same_totals_again()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);
        await f.Run();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""{"exported":true,"lines":0,"series":1}""" + "\n");
        f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input).Value.ShouldBe(100);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task An_endpoint_that_does_not_accept_the_totals_keeps_the_lines_for_the_next_run(HttpStatusCode status, bool fault)
    {
        // Arrange
        using var f = new AgentUsageExportFixture { Status = status, Fault = fault };
        f.Append(First);
        var refused = await f.Run();
        f.Status = HttpStatusCode.OK;
        f.Fault = false;
        f.Append(Second);

        // Act
        var result = await f.Run();

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ShouldFail(2, "UNPROVEN: the usage is recorded but was not exported");
        refused.Output.ShouldBeEmpty();
        result.ShouldSucceedQuietly();
        f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input).Value.ShouldBe(101);
    }

    [Fact]
    public async Task A_line_that_is_still_being_written_waits_for_the_next_run()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + Second[..40]);
        var early = await f.Run();
        var counted = f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input).Value;
        f.Append(Second[40..]);

        // Act
        var result = await f.Run();

        // Assert
        early.ShouldSucceedQuietly();
        counted.ShouldBe(100);
        result.ShouldSucceedQuietly();
        f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input).Value.ShouldBe(101);
    }

    [Fact]
    public async Task A_ledger_that_was_emptied_is_read_from_its_start_and_adds_to_the_totals()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + Second);
        await f.Run();
        await File.WriteAllTextAsync(f.LedgerPath, Second, TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        f.Sent().ShouldHaveSingleItem(static point => point.Metric == Input).Value.ShouldBe(102);
    }

    [Fact]
    public async Task Nothing_is_sent_while_there_is_no_usage()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""{"exported":false,"reason":"no usage is recorded"}""" + "\n");
        f.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_export_does_not_run_while_one_holds_the_ledger()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);
        await using var held = new FileStream(f.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""{"exported":false,"reason":"another export is running"}""" + "\n");
        f.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","input":1,"output":2}""")]
    [InlineData("""{"harness":"her mes","provider":"anthropic","model":"m","input":1,"output":2}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","input":-1,"output":2}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","input":1.5,"output":2}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","input":"1","output":2}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","input":1}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","agent":7,"input":1,"output":2}""")]
    [InlineData("""{"harness":"hermes","provider":"anthropic","model":"m","input":9007199254740993,"output":2}""")]
    public async Task A_line_that_is_not_usage_stops_the_export_and_is_named_by_its_number(string line)
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First + line + "\n" + Second);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "REJECTED: ledger line 2 is not a usage record; nothing was exported.");
        result.Output.ShouldBeEmpty();
        f.Requests.ShouldBeEmpty();
        f.TotalsPath.ShouldNotExistAsFile("a refused ledger must not move the totals");
    }

    [Fact]
    public async Task A_totals_file_that_cannot_be_read_stops_the_export_instead_of_starting_again_from_zero()
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);
        await File.WriteAllTextAsync(f.TotalsPath, "{", TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "REJECTED: the totals file is not readable; nothing was exported.");
        f.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("otlpUrl: http://metrics", "otlpUrl: http://user:pw@metrics")]
    [InlineData("otlpUrl: http://metrics", "otlpUrl: ftp://metrics")]
    [InlineData("/opentelemetry/v1/metrics", "/opentelemetry/v1/metrics?extra=1")]
    [InlineData("ledger: usage", "ledgers: usage")]
    [InlineData("ledger: usage", "ledger: usage\nsurprise: 1")]
    [InlineData("version: 1", "version: 2")]
    public async Task An_invalid_declaration_is_refused_before_anything_is_read_or_sent(string from, string to)
    {
        // Arrange
        using var f = new AgentUsageExportFixture();
        f.Append(First);

        // Act
        var result = await f.Run(AgentUsageExportFixture.Declaration.Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid agent usage export declaration");
        f.Requests.ShouldBeEmpty();
        f.TotalsPath.ShouldNotExistAsFile();
    }
}
