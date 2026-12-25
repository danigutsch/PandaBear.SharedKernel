namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A tool result that has no text of its own.</summary>
internal sealed class NoText
{
    /// <summary>Returns no text.</summary>
    public override string? ToString() => null;
}
