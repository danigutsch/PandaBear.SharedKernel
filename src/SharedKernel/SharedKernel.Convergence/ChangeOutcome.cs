namespace SharedKernel.Convergence;

/// <summary>The disposition of one change in an apply run.</summary>
public enum ChangeOutcome
{
    /// <summary>The change reported success.</summary>
    Applied,

    /// <summary>The change returned a failure or threw.</summary>
    Failed,

    /// <summary>The step classified the change as unsupported.</summary>
    Unsupported,

    /// <summary>The change needs elevation and the caller did not authorize it.</summary>
    ElevationDenied,
}
