namespace SharedKernel.Workstation;

/// <summary>What the units of the SSH server should do.</summary>
internal enum SshListenerTarget
{
    /// <summary>What they do now.</summary>
    Unchanged,

    /// <summary>The socket listens.</summary>
    Listening,

    /// <summary>Nothing runs or starts with the system.</summary>
    Off,
}
