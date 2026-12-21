namespace SharedKernel.Sandbox.Containers;

/// <summary>How much a command may use before it is stopped.</summary>
public sealed record SandboxLimits
{
    /// <summary>Gets the longest a command may run. The default is ten minutes.</summary>
    public TimeSpan Time { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets the memory of the container in bytes, files in <c>/tmp</c> included. The default is 4 GiB.</summary>
    public long Memory { get; init; } = 4L * 1024 * 1024 * 1024;

    /// <summary>Gets the most processes and threads at one time. The default is 1,024.</summary>
    public int Processes { get; init; } = 1024;

    /// <summary>Gets the most bytes kept of the standard output, and of the standard error. The end is kept. The default is 65,536.</summary>
    public int Output { get; init; } = 64 * 1024;

    /// <summary>Gets the most bytes that the files of the workspace and the home directory may hold together. Links do not count. The default is 16 GiB.</summary>
    public long Disk { get; init; } = 16L * 1024 * 1024 * 1024;

    /// <summary>Gets the fewest bytes that must stay free on the disks of the workspace, the home directory and the containers. The default is 4 GiB.</summary>
    public long FreeDisk { get; init; } = 4L * 1024 * 1024 * 1024;
}
