namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>The exit code and the text of a tool run.</summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">What the tool wrote to standard output.</param>
/// <param name="Error">What the tool wrote to standard error.</param>
internal sealed record ToolResult(int ExitCode, string Output, string Error);
