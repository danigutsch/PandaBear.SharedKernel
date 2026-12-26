namespace SharedKernel.Workstation;

/// <summary>The two ends of the connection to a container engine.</summary>
public enum EngineRole
{
    /// <summary>The Linux host, or WSL distribution, that runs the engine.</summary>
    Server,

    /// <summary>The Windows host whose programs use the engine.</summary>
    Client,
}
