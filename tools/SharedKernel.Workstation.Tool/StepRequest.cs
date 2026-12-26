using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>A <c>plan</c> or <c>apply</c> of one step.</summary>
/// <param name="Configuration">The configuration.</param>
/// <param name="Root">The absolute root of the repository.</param>
/// <param name="ParseResult">The parsed command line.</param>
/// <param name="Apply">Whether to change the host.</param>
/// <param name="Output">Receives the changes.</param>
/// <param name="Error">Receives why a step is blocked or a change failed.</param>
internal sealed record StepRequest(
    WorkstationConfiguration Configuration, string Root, ParseResult ParseResult, bool Apply, TextWriter Output, TextWriter Error);
