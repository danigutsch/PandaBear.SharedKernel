namespace SharedKernel.Workstation;

/// <summary>What the provider knows about the guest.</summary>
internal enum GuestState
{
    /// <summary>There is no such guest.</summary>
    Missing,

    /// <summary>An earlier creation stopped part way.</summary>
    Incomplete,

    /// <summary>The guest is complete and does not run.</summary>
    Stopped,

    /// <summary>The guest runs.</summary>
    Running,
}
