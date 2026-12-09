using Microsoft.CodeAnalysis;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>The value a local holds at one of its references, as far as straight-line code decides it.</summary>
internal sealed class ReachingDefinition
{
    /// <summary>Gets the value of the last definite write before the reference, or null when there is none.</summary>
    public IOperation? Initializer { get; private set; }

    /// <summary>Gets a value indicating whether a later write made the value unknown.</summary>
    public bool IsAmbiguous { get; private set; }

    /// <summary>Records a write that definitely gives the local the given value.</summary>
    /// <param name="value">The written value, or null for a declaration without an initializer.</param>
    public void Define(IOperation? value)
    {
        Initializer = value;
        IsAmbiguous = false;
    }

    /// <summary>Records a write whose effect on the local cannot be decided.</summary>
    public void Invalidate()
    {
        Initializer = null;
        IsAmbiguous = true;
    }
}
