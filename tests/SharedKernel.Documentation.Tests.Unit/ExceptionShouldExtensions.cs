namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Assertions on the exceptions the documentation generator and checker throw.</summary>
internal static class ExceptionShouldExtensions
{
    /// <summary>Verifies that the exception message names every given fragment, compared ordinally.</summary>
    /// <param name="exception">The thrown exception.</param>
    /// <param name="fragments">The block, path or reason the message must name.</param>
    public static void ShouldMention(this Exception exception, params string[] fragments)
    {
        ArgumentNullException.ThrowIfNull(exception);
        foreach (var fragment in fragments)
        {
            exception.Message.ShouldContain(fragment, StringComparison.Ordinal);
        }
    }
}
