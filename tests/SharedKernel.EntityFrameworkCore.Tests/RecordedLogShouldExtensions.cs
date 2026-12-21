using Microsoft.Extensions.Logging;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Named expectations on recorded log records.</summary>
internal static class RecordedLogShouldExtensions
{
    /// <summary>Asserts that exactly one record has the error level and returns it.</summary>
    public static RecordedLog ShouldHaveOneError(this RecordingLogger logger) =>
        logger.Records.ShouldHaveSingleItem(record => record.Level == LogLevel.Error);

    /// <summary>Asserts that the record's structured state holds the value under the name.</summary>
    public static void ShouldHaveState(this RecordedLog record, string name, object? value) =>
        record.State.ShouldContain(new KeyValuePair<string, object?>(name, value));
}
