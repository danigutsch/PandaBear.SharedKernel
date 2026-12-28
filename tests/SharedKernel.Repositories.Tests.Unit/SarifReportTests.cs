using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards how scanner reports in SARIF 2.1.0 are read.</summary>
public sealed class SarifReportTests
{
    private const string Gitleaks = """
        {
          "$schema": "https://json.schemastore.org/sarif-2.1.0.json",
          "version": "2.1.0",
          "runs": [
            {
              "tool": {
                "driver": {
                  "name": "gitleaks",
                  "semanticVersion": "v8.0.0",
                  "rules": [
                    { "id": "github-pat", "shortDescription": { "text": "GitHub token" } },
                    { "id": "generic-api-key", "shortDescription": { "text": "Generic key" } }
                  ]
                }
              },
              "results": [
                {
                  "message": { "text": "github-pat has detected secret for file src/App.cs." },
                  "ruleId": "github-pat",
                  "locations": [
                    {
                      "physicalLocation": {
                        "artifactLocation": { "uri": "src/App.cs" },
                        "region": { "startLine": 12, "startColumn": 5, "endLine": 12, "endColumn": 45, "snippet": { "text": "REDACTED" } }
                      }
                    }
                  ],
                  "partialFingerprints": { "commitSha": "" }
                }
              ]
            }
          ]
        }
        """;

    private const string Analyzer = """
        {
          "version": "2.1.0",
          "runs": [
            {
              "tool": {
                "driver": {
                  "name": "Analyzer",
                  "rules": [
                    { "id": "A001", "defaultConfiguration": { "level": "error" }, "messageStrings": { "default": { "text": "The value '{0}' reaches {1}." } } },
                    { "id": "A002", "defaultConfiguration": { "level": "note" } },
                    { "id": "A003" }
                  ]
                }
              },
              "results": [
                { "ruleId": "A001", "ruleIndex": 0, "message": { "id": "default", "arguments": ["name", "the query"] },
                  "locations": [{ "physicalLocation": { "artifactLocation": { "uri": "src/My%20File.cs", "uriBaseId": "SRCROOT" }, "region": { "startLine": 3 } } }] },
                { "ruleId": "A002", "message": { "text": "By the id of the rule." } },
                { "rule": { "id": "A003", "index": 2 }, "message": { "text": "A rule without a level." }, "locations": [{ "physicalLocation": { "artifactLocation": { "uri": "a.cs" } } }] },
                { "ruleId": "A001", "level": "warning", "message": { "text": "The result says its own level." } },
                { "ruleId": "A001", "kind": "pass", "message": { "text": "Not a failure." } },
                { "ruleId": "Unknown", "kind": "fail", "message": { "text": "No such rule." } },
                { "message": { "id": "missing" } },
                { }
              ]
            },
            {
              "tool": { "driver": { "name": "Second" } },
              "results": [{ "ruleId": "S1", "level": "none", "message": { "text": "Another run." } }]
            }
          ]
        }
        """;

    [Fact]
    public void A_report_of_a_secret_scanner_is_read()
    {
        // Act
        var report = SarifReport.Parse(Encoding.UTF8.GetBytes(Gitleaks));

        // Assert
        report.Runs.ShouldBe(1);
        report.Results.ShouldHaveSingleItem().ShouldBe(
            new SarifResult("gitleaks", "github-pat", SarifLevel.Warning, "github-pat has detected secret for file src/App.cs.", "src/App.cs", 12));
    }

    [Fact]
    public void A_report_with_several_runs_gives_the_results_of_all_in_order()
    {
        // Act
        var report = SarifReport.Parse(Encoding.UTF8.GetBytes(Analyzer));

        // Assert
        report.Runs.ShouldBe(2);
        report.Results.ShouldBe([
            new SarifResult("Analyzer", "A001", SarifLevel.Error, "The value 'name' reaches the query.", "src/My File.cs", 3),
            new SarifResult("Analyzer", "A002", SarifLevel.Note, "By the id of the rule.", null, null),
            new SarifResult("Analyzer", "A003", SarifLevel.Warning, "A rule without a level.", "a.cs", null),
            new SarifResult("Analyzer", "A001", SarifLevel.Warning, "The result says its own level.", null, null),
            new SarifResult("Analyzer", "A001", SarifLevel.None, "Not a failure.", null, null),
            new SarifResult("Analyzer", "Unknown", SarifLevel.Warning, "No such rule.", null, null),
            new SarifResult("Analyzer", null, SarifLevel.Warning, "missing", null, null),
            new SarifResult("Analyzer", null, SarifLevel.Warning, string.Empty, null, null),
            new SarifResult("Second", "S1", SarifLevel.None, "Another run.", null, null),
        ]);
    }

    [Fact]
    public void A_report_without_results_is_empty()
    {
        // Act
        var report = SarifReport.Parse("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}},"results":[]}]}"""u8);

        // Assert
        report.Runs.ShouldBe(1);
        report.Results.ShouldBeEmpty();
    }

    [Fact]
    public void A_report_without_runs_is_empty()
    {
        // Act
        var report = SarifReport.Parse("""{"version":"2.1.0","runs":[]}"""u8);

        // Assert
        report.Runs.ShouldBe(0);
        report.Results.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not-json", "is not JSON")]
    [InlineData("[]", "is not a JSON object")]
    [InlineData("""{"runs":[]}""", "has no version")]
    [InlineData("""{"version":"2.0.0","runs":[]}""", "has the version \"2.0.0\"")]
    [InlineData("""{"version":2.1,"runs":[]}""", "has no version")]
    [InlineData("""{"version":"2.1.0"}""", "has no list of runs")]
    [InlineData("""{"version":"2.1.0","runs":{}}""", "has no list of runs")]
    [InlineData("""{"version":"2.1.0","runs":[7]}""", "Run 1 is not an object")]
    [InlineData("""{"version":"2.1.0","runs":[{"results":[]}]}""", "Run 1 does not name its tool")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":" "}},"results":[]}]}""", "Run 1 does not name its tool")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}}}]}""", "has no list of results, so the scan did not finish")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}},"results":null}]}""", "has no list of results, so the scan did not finish")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}},"results":[3]}]}""", "Result 1 of \"scanner\" is not an object")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}},"results":[{"level":"fatal"}]}]}""", "has the level \"fatal\"")]
    [InlineData("""{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"scanner"}},"results":[{"level":7}]}]}""", "has a level that is not text")]
    public void A_report_that_cannot_be_trusted_is_refused_with_the_reason(string json, string expected)
    {
        // Act
        Action parse = () => SarifReport.Parse(Encoding.UTF8.GetBytes(json));

        // Assert
        parse.ShouldThrow<InvalidDataException>().Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"artifactLocation":{"uri":7}}""", null, null)]
    [InlineData("""{"artifactLocation":{"uri":"a.cs"},"region":{"startLine":0}}""", "a.cs", null)]
    [InlineData("""{"artifactLocation":{"uri":"a.cs"},"region":{"startLine":"4"}}""", "a.cs", null)]
    [InlineData("""{"artifactLocation":{"uri":"a.cs"},"region":{"startLine":2.5}}""", "a.cs", null)]
    [InlineData("""{"artifactLocation":{"uri":"file:///work/src/a.cs"},"region":{"startLine":9}}""", "file:///work/src/a.cs", 9)]
    [InlineData("""{"region":{"startLine":9}}""", null, 9)]
    public void A_place_that_is_not_as_the_standard_says_is_left_out(string place, string? file, int? line)
    {
        // Arrange
        var json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"s"}},"results":[{"locations":[{"physicalLocation":""" + place + "}]}]}]}";

        // Act
        var result = SarifReport.Parse(Encoding.UTF8.GetBytes(json)).Results.ShouldHaveSingleItem();

        // Assert
        result.File.ShouldBe(file);
        result.Line.ShouldBe(line);
    }

    [Fact]
    public void Only_the_first_place_of_a_result_is_kept()
    {
        // Arrange
        var json = """
            {"version":"2.1.0","runs":[{"tool":{"driver":{"name":"s"}},"results":[{"locations":[
              {"physicalLocation":{"artifactLocation":{"uri":"first.cs"},"region":{"startLine":1}}},
              {"physicalLocation":{"artifactLocation":{"uri":"second.cs"},"region":{"startLine":2}}}]}]}]}
            """u8;

        // Act
        var result = SarifReport.Parse(json).Results.ShouldHaveSingleItem();

        // Assert
        result.File.ShouldBe("first.cs");
        result.Line.ShouldBe(1);
    }

    [Fact]
    public void The_level_of_a_rule_in_an_extension_is_found()
    {
        // Arrange
        var json = """
            {"version":"2.1.0","runs":[{"tool":{"driver":{"name":"s","rules":[{"id":"D1","defaultConfiguration":{"level":"note"}}]},
              "extensions":[{"name":"plugin","rules":[{"id":"E1","defaultConfiguration":{"level":"error"}}]}]},
              "results":[{"rule":{"id":"E1","index":0,"toolComponent":{"index":0}}}]}]}
            """u8;

        // Act
        var result = SarifReport.Parse(json).Results.ShouldHaveSingleItem();

        // Assert
        result.RuleId.ShouldBe("E1");
        result.Level.ShouldBe(SarifLevel.Error);
    }

    [Fact]
    public async Task A_report_is_read_from_a_stream()
    {
        // Arrange
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Gitleaks));

        // Act
        var report = await SarifReport.Read(stream, SarifReport.DefaultMaxBytes, TestContext.Current.CancellationToken);

        // Assert
        report.Results.ShouldHaveSingleItem().RuleId.ShouldBe("github-pat");
    }

    [Fact]
    public async Task A_report_over_the_limit_is_refused_before_it_is_parsed()
    {
        // Arrange
        var bytes = Encoding.UTF8.GetBytes(Gitleaks);
        using var stream = new MemoryStream(bytes);

        // Act
        Func<Task> read = async () => await SarifReport.Read(stream, bytes.Length - 1, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<InvalidDataException>();
        exception.Message.ShouldContain("larger than", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_report_of_exactly_the_limit_is_read()
    {
        // Arrange
        var bytes = Encoding.UTF8.GetBytes(Gitleaks);
        using var stream = new MemoryStream(bytes);

        // Act
        var report = await SarifReport.Read(stream, bytes.Length, TestContext.Current.CancellationToken);

        // Assert
        report.Runs.ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task The_limit_is_above_zero(int maxBytes)
    {
        // Arrange
        using var stream = new MemoryStream();

        // Act
        Func<Task> read = async () => await SarifReport.Read(stream, maxBytes, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<ArgumentOutOfRangeException>();
        exception.ParamName.ShouldBe("maxBytes");
    }

    [Fact]
    public void A_deeply_nested_report_is_refused_and_does_not_end_the_process()
    {
        // Arrange
        var json = Encoding.UTF8.GetBytes(new string('[', 5000));

        // Act
        Action parse = () => SarifReport.Parse(json);

        // Assert
        parse.ShouldThrow<InvalidDataException>().Message.ShouldContain("is not JSON", StringComparison.Ordinal);
    }
}
