namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE015 code fix that makes a JSON serializer context case-insensitive for property names.</summary>
public sealed class CaseInsensitiveJsonContextCodeFixTests
{
    private const string DiagnosticId = "SKSTYLE015";

    [Theory]
    [InlineData("", "[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]")]
    [InlineData("[JsonSourceGenerationOptions(WriteIndented = true)]", "[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true)]")]
    [InlineData("[JsonSourceGenerationOptions(JsonSerializerDefaults.General, WriteIndented = true)]", "[JsonSourceGenerationOptions(JsonSerializerDefaults.General, WriteIndented = true, PropertyNameCaseInsensitive = true)]")]
    [InlineData("[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = false)]", "[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]")]
    [InlineData("[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = false, WriteIndented = true)]", "[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, WriteIndented = true)]")]
    public async Task Fix_adds_or_updates_the_option_and_preserves_other_options(string existing, string expected)
    {
        // Arrange
        var scenario = await StyleFixScenario.AtMarker(
            $$"""
            using System.Text.Json;
            using System.Text.Json.Serialization;
            public sealed record Payload(string Name);
            {{existing}}
            [JsonSerializable(typeof(Payload))]
            internal sealed partial class GitHubJsonContext : JsonSerializerContext;
            """,
            DiagnosticId,
            "GitHubJsonContext");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain(expected, StringComparison.Ordinal);
        fix.Text.Split("JsonSourceGenerationOptions").Length.ShouldBe(2);
        fix.Text.ShouldContain("[JsonSerializable(typeof(Payload))]", StringComparison.Ordinal);
    }
}
