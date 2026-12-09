namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>The state of resolving a composed URI: still collecting its authority, or decided.</summary>
internal readonly struct UriResolution
{
    private UriResolution(bool isDecided, ServiceBoundary? destination)
    {
        IsDecided = isDecided;
        Destination = destination;
    }

    /// <summary>Gets the state in which the authority is not complete yet.</summary>
    public static UriResolution Pending => default;

    /// <summary>Gets the state in which the URI is decided to name no catalogued service.</summary>
    public static UriResolution Unresolved => new(isDecided: true, destination: null);

    /// <summary>Gets a value indicating whether no later component can change the result.</summary>
    public bool IsDecided { get; }

    /// <summary>Gets the service the URI names, or null when it names none.</summary>
    public ServiceBoundary? Destination { get; }

    /// <summary>Creates the state in which the authority is complete.</summary>
    /// <param name="destination">The service the authority names, or null when it names none.</param>
    /// <returns>The decided state.</returns>
    public static UriResolution Decided(ServiceBoundary? destination) => new(isDecided: true, destination);
}
