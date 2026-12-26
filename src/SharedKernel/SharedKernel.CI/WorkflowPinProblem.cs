namespace SharedKernel.CI;

/// <summary>One refused pin or unreadable file that a pin check found.</summary>
/// <param name="path">The root-relative path of the file, with control characters escaped.</param>
/// <param name="line">The line of the file, counted from 1.</param>
/// <param name="message">What is wrong at that line.</param>
public sealed class WorkflowPinProblem(string path, int line, string message)
{
    /// <summary>Gets the root-relative path of the file, with control characters escaped.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the line of the file, counted from 1.</summary>
    public int Line { get; } = line;

    /// <summary>Gets what is wrong at that line.</summary>
    public string Message { get; } = message;

    /// <summary>Returns the problem as <c>path:line: message</c>.</summary>
    public override string ToString() => $"{Path}:{Line}: {Message}";
}
