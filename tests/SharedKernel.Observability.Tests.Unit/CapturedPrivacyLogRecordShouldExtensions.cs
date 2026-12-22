namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Assertions on the log records the privacy tests capture.</summary>
internal static class CapturedPrivacyLogRecordShouldExtensions
{
    /// <summary>Asserts the record kept the attribute with the exact name and value.</summary>
    /// <param name="record">The captured record.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The expected value.</param>
    public static void ShouldHaveAttribute(this CapturedPrivacyLogRecord record, string name, object? value)
    {
        record.Attributes.ShouldContain(attribute => attribute.Key == name && Equals(attribute.Value, value));
    }

    /// <summary>Asserts the record lost its formatted message, exception and scopes.</summary>
    /// <param name="record">The captured record.</param>
    public static void ShouldBeStripped(this CapturedPrivacyLogRecord record)
    {
        record.FormattedMessage.ShouldBeNull();
        record.Exception.ShouldBeNull();
        record.ScopeCount.ShouldBe(0);
    }
}
