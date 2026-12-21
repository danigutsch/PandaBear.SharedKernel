namespace SharedKernel.Blazor.Tests;

/// <summary>Assertions on what a failure reporter logged and counted.</summary>
internal static class ReportingShouldExtensions
{
    /// <summary>Asserts that one failure was counted, with the given value in a tag.</summary>
    /// <param name="meters">The collected measurements.</param>
    /// <param name="tag">The tag name.</param>
    /// <param name="value">The expected value.</param>
    public static void ShouldHaveCountedOne(this MeterCollector meters, string tag, string value) =>
        meters.Measurements.ShouldHaveSingleItem().Tags[tag].ShouldBe(value);

    /// <summary>Asserts that one record was logged, with the given text in a state entry.</summary>
    /// <param name="logger">The collected records.</param>
    /// <param name="key">The state key.</param>
    /// <param name="value">The expected value.</param>
    public static void ShouldHaveLoggedOne(this RecordingLogger<UiFailureReporter> logger, string key, string value) =>
        logger.Records.ShouldHaveSingleItem().State.Where(pair => pair.Key == key).ShouldHaveSingleItem().Value.ShouldBeOfType<string>().ShouldBe(value);
}
