namespace SharedKernel.PlaywrightMcp.Tests.Unit;

/// <summary>Resolved runtimes in the starting states that the container argument tests name.</summary>
internal static class PlaywrightRuntimes
{
    /// <summary>The endpoint of the local Docker daemon.</summary>
    public const string LocalDockerEndpoint = "unix:///var/run/docker.sock";

    /// <summary>Docker on the local endpoint with the secure defaults: no network access and omitted image responses.</summary>
    public static PlaywrightMcpRuntime LocalDocker() => new(
        ContainerEngine.Docker,
        FakeMachine.GetExecutablePath("docker"),
        false,
        "omit",
        DockerEndpoint: LocalDockerEndpoint);

    /// <summary>Docker on the local endpoint with network access and image responses opted in.</summary>
    public static PlaywrightMcpRuntime LocalDockerWithNetworkAndImages() => new(
        ContainerEngine.Docker,
        FakeMachine.GetExecutablePath("docker"),
        true,
        "allow",
        DockerEndpoint: LocalDockerEndpoint);

    /// <summary>Docker with the named context selected and its endpoint not yet probed.</summary>
    /// <param name="context">The Docker context name.</param>
    public static PlaywrightMcpRuntime DockerWithContext(string context) => new(
        ContainerEngine.Docker,
        FakeMachine.GetExecutablePath("docker"),
        false,
        "omit",
        context);

    /// <summary>Podman with the secure defaults.</summary>
    public static PlaywrightMcpRuntime Podman() => new(
        ContainerEngine.Podman,
        FakeMachine.GetExecutablePath("podman"),
        false,
        "omit");
}
