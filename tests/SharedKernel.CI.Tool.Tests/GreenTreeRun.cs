namespace SharedKernel.CI.Tool.Tests;

/// <summary>One run of <c>ci find-green-tree</c>.</summary>
/// <param name="Command">The exit code and the captured output.</param>
/// <param name="Outputs">What the run appended to the step output file, or an empty text when it wrote none.</param>
internal sealed record GreenTreeRun(CommandRun Command, string Outputs);
