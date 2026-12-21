using SharedKernel.Results;

namespace SharedKernel.Tabular.Tests.Unit;

/// <summary>Named expectations for the results and rows that the CSV tests read.</summary>
internal static class CsvResultShouldExtensions
{
    /// <summary>Asserts that the result failed and that its error detail contains the text.</summary>
    /// <param name="result">The parse or create result.</param>
    /// <param name="detail">The text the error detail must contain.</param>
    public static void ShouldFailWithDetailContaining(this Result<CsvDocument> result, string detail)
    {
        result.IsSuccess.ShouldBeFalse();
        result.ErrorDetails.ShouldNotBeNull();
        result.ErrorDetails.Detail.ShouldContain(detail, StringComparison.Ordinal);
    }

    /// <summary>Asserts that the result failed with exactly the error detail of the other result.</summary>
    /// <param name="result">The result of the entry point under test.</param>
    /// <param name="reference">The result whose error detail is the expected one.</param>
    public static void ShouldFailWithTheDetailOf(this Result<CsvDocument> result, Result<CsvDocument> reference) =>
        result.ErrorDetails!.Detail.ShouldBe(reference.ErrorDetails!.Detail);

    /// <summary>Asserts that the row holds exactly the values, in order.</summary>
    /// <param name="row">The row.</param>
    /// <param name="values">The expected values.</param>
    public static void ShouldHaveValues(this CsvRow row, params string[] values) =>
        row.ToArray().ShouldBe(values);
}
