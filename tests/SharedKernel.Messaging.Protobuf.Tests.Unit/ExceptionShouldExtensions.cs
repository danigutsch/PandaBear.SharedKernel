namespace SharedKernel.Messaging.Protobuf.Tests.Unit;

/// <summary>Assertions on the exceptions that the Protobuf messaging code throws.</summary>
internal static class ExceptionShouldExtensions
{
    /// <summary>Asserts that the message names every fragment, so the error tells the caller what to fix.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="fragments">The text that the message must contain, compared ordinally.</param>
    public static void ShouldMention(this Exception exception, params string[] fragments)
    {
        foreach (var fragment in fragments)
        {
            exception.Message.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }
}
