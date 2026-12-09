namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one generator command.</summary>
/// <param name="Exit">The exit code.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Standard error.</param>
internal sealed record GeneratorRun(int Exit, string Output, string Error)
{
    /// <summary>Gets everything the command wrote.</summary>
    internal string Transcript => Output + Error;
}
