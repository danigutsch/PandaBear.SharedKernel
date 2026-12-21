namespace SharedKernel.LoadTesting.K6.Tests.Unit;

/// <summary>Assertions on the exception a k6 operation refuses with.</summary>
internal static class ExceptionShouldExtensions
{
    /// <summary>Asserts that the operation refused with an <see cref="InvalidOperationException"/> whose message is exactly <paramref name="message"/>.</summary>
    /// <param name="exception">The exception the operation threw, or <see langword="null"/> when it did not throw.</param>
    /// <param name="message">The expected message.</param>
    public static void ShouldBeRefusedWith(this Exception? exception, string message) =>
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe(message);
}
