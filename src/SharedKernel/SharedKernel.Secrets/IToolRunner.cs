namespace SharedKernel.Secrets;

/// <summary>Runs a child process. Tests replace it with a fake.</summary>
public interface IToolRunner
{
    /// <summary>Runs the request and waits for the process to exit.</summary>
    /// <param name="request">The program, arguments, environment, and standard input.</param>
    /// <param name="cancellationToken">Cancels the wait and ends the process.</param>
    /// <returns>The exit code and output. The caller disposes it.</returns>
    Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Runs the request with the caller's standard input, output, and error, such as a terminal, so a person can work with
    /// the child, and waits for it to exit without a time limit. With <see cref="ToolRequest.HasEndedInput"/> its standard input has already ended.
    /// Nothing the child prints passes through the caller.
    /// </summary>
    /// <param name="request">The program, arguments, and environment. Its standard input must be empty.</param>
    /// <param name="cancellationToken">
    /// Cancels the wait and ends the process: at once, or after a grace period when <see cref="ToolRequest.EndsGracefully"/> is set.
    /// </param>
    /// <returns>The exit code, also of a canceled process that ended by itself within the grace period.</returns>
    /// <exception cref="OperationCanceledException">The process was killed.</exception>
    Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken);
}
