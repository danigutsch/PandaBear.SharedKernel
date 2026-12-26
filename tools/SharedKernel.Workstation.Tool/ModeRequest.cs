using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>A <c>plan</c> or an <c>apply</c>, before the configuration is read.</summary>
/// <param name="Root">The absolute root of the repository.</param>
/// <param name="ParseResult">The parsed command line.</param>
/// <param name="Apply">Whether to change the host.</param>
/// <param name="Output">Receives the changes.</param>
/// <param name="Error">Receives why a step is blocked or a change failed.</param>
internal record ModeRequest(string Root, ParseResult ParseResult, bool Apply, TextWriter Output, TextWriter Error);
