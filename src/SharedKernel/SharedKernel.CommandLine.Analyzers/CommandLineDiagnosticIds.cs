namespace SharedKernel.CommandLine.Analyzers;

/// <summary>
/// Exposes the public diagnostic identifiers for SharedKernel command-line analyzers.
/// </summary>
public static class CommandLineDiagnosticIds
{
    /// <summary>
    /// Diagnostic emitted when a tool sends an HTTP request itself instead of calling a client in a library.
    /// </summary>
    public const string ToolHttpRequest = "SKCLI001";

    /// <summary>
    /// Diagnostic emitted when a tool executable declares a type besides the type of its entry point.
    /// </summary>
    public const string ToolImplementationType = "SKCLI002";
}
