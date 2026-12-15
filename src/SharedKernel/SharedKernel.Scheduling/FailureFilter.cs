namespace SharedKernel.Scheduling;

/// <summary>Decides which failures a background loop may report and survive. Linked as a source file into the packages that need it.</summary>
internal static class FailureFilter
{
    /// <summary>Returns whether a failure is an ordinary one: not memory exhaustion, a stack overflow or a thread abort.</summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when the loop may log the failure and go on.</returns>
    internal static bool CanReport(Exception exception) => exception is not OutOfMemoryException
        and not StackOverflowException and not ThreadAbortException;
}
