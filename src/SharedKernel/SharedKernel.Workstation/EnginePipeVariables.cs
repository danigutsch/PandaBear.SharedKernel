using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// The variables of the Windows account that decide which engine a program of the Docker API uses. The pipe has the default name of these
/// programs, so <c>DOCKER_HOST</c> must be missing. Testcontainers starts its cleanup container with the socket of the engine: the path in the
/// distribution, and the right to use it. See https://dotnet.testcontainers.org/custom_configuration/.
/// </summary>
/// <param name="declaration">The declaration.</param>
/// <param name="socketPath">The socket of the engine in the distribution.</param>
/// <param name="host">The host.</param>
internal sealed class EnginePipeVariables(EnginePipeDeclaration declaration, string socketPath, IEnginePipeHost host)
{
    private const string DockerHost = "DOCKER_HOST";

    /// <summary>Returns the changes that the variables need.</summary>
    /// <exception cref="InvalidOperationException">A variable has a value that the command must not replace.</exception>
    public IEnumerable<PlannedChange> Plan()
    {
        if (host.MachineVariable(DockerHost) is not null)
        {
            throw new InvalidOperationException($"{DockerHost} is a variable of the whole host, and programs use it instead of the pipe. An administrator must remove it.");
        }

        List<PlannedChange> changes = [];
        if (host.UserVariable(DockerHost) is { } former)
        {
            changes.Add(declaration.RetiredDockerHosts.Contains(former, StringComparer.Ordinal)
                ? Change($"remove the user variable {DockerHost}", DockerHost, former, null)
                : throw Conflict(DockerHost, "Remove it, or add its value to retiredDockerHosts."));
        }

        foreach (var (name, value) in ((string, string)[])[("TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE", socketPath), ("TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED", "true")])
        {
            var installed = host.UserVariable(name);
            if (installed is null)
            {
                changes.Add(Change($"set the user variable {name} to {value}", name, null, value));
            }
            else if (installed != value)
            {
                throw Conflict(name, $"Remove it, or set it to {value}.");
            }
        }

        return changes;
    }

    // WHY: The address of an engine can have a password, so the message does not quote the value.
    private static InvalidOperationException Conflict(string name, string advice) => new($"The user variable {name} has a value that this command does not replace. {advice}");

    private PlannedChange Change(string description, string name, string? planned, string? value) => StepGuard.Change(description, ChangePrivilege.Unprivileged, _ =>
    {
        if (host.UserVariable(name) != planned)
        {
            throw new InvalidOperationException($"The user variable {name} changed after it was read, and was kept. Run the command again.");
        }

        host.SetUserVariable(name, value);
        return Task.CompletedTask;
    });
}
