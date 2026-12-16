namespace SharedKernel.Blazor;

/// <summary>The kind of a toast, which chooses its title, its markup class and how assistive technology announces it.</summary>
public enum ToastKind
{
    /// <summary>An action succeeded. Announced politely.</summary>
    Success,

    /// <summary>An action failed. Announced at once.</summary>
    Error,

    /// <summary>Something needs attention. Announced politely.</summary>
    Warning,

    /// <summary>Neutral information. Announced politely.</summary>
    Info,
}
