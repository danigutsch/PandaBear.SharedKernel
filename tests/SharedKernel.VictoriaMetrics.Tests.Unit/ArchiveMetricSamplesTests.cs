using System.Text.Json;

namespace SharedKernel.VictoriaMetrics.Tests.Unit;

/// <summary>Checks native account identity, finite values and duplicate evidence at the provider boundary.</summary>
public sealed class ArchiveMetricSamplesTests
{
    [Theory]
    [InlineData("""{"resultType":"scalar","result":[12,"2"]}""")]
    [InlineData("""{"resultType":"vector","result":{}}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{},"value":[12,"2"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":null},"value":[12,"2"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":[12]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":["bad","2"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":[1e309,"2"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":[12,"NaN"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":[12,"+Inf"]}]}""")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{"key":"active"},"value":[12,"2"]},{"metric":{"key":"active"},"value":[12,"2"]}]}""")]
    public void Ambiguous_or_malformed_native_samples_cannot_prove_an_archive(string json)
    {
        // Arrange
        using var data = JsonDocument.Parse(json);

        // Act
        var result = ArchiveMetricSamples.Read(data.RootElement, "batch", "key", new HashSet<string>(StringComparer.Ordinal) { "active" });

        // Assert
        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Other_producers_and_absent_members_remain_distinguishable_from_a_required_value()
    {
        // Arrange
        using var data = JsonDocument.Parse("""
            {"resultType":"vector","result":[{"metric":{"key":"active"},"value":[12,"0"]},{"metric":{"key":"disabled"},"value":[12,"nan"]}]}
            """);

        // Act
        var result = ArchiveMetricSamples.Read(data.RootElement, "batch", "key", new HashSet<string>(StringComparer.Ordinal) { "active", "absent" });

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Keys.ShouldBe(["active"]);
        result.Value["active"].ShouldBe(0);
    }
}
