using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// The variables of the Windows account that decide which engine a program of the Docker API uses. <c>DOCKER_HOST</c> can only name the pipe, and
/// must do so when the pipe does not have the default name of these programs. Testcontainers starts its cleanup container with the socket of the engine: the path in the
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
        RequireNoOtherWay();
        List<PlannedChange> changes = [.. PlanDockerHost()];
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

    /// <summary>Checks that no variable leads programs past the pipe, whatever the declared values are.</summary>
    private void RequireNoOtherWay()
    {
        foreach (var name in (string[])["DOCKER_CONTEXT", "DOCKER_TLS", "DOCKER_TLS_VERIFY"])
        {
            if ((host.UserVariable(name) ?? host.MachineVariable(name)) is not null)
            {
                throw new InvalidOperationException($"The variable {name} of the account or the whole host leads programs past the pipe, or asks for TLS there. Remove it.");
            }
        }

        if (host.MachineVariable(DockerHost) is { } shared && !declaration.IsDockerHost(shared))
        {
            throw new InvalidOperationException($"{DockerHost} is a variable of the whole host, and programs use it instead of the pipe. An administrator must remove it.");
        }
    }

    private IEnumerable<PlannedChange> PlanDockerHost()
    {
        var former = host.UserVariable(DockerHost);
        if (former is not null && declaration.IsDockerHost(former))
        {
            return [];
        }

        if (former is not null && !declaration.RetiredDockerHosts.Contains(former, StringComparer.Ordinal))
        {
            throw Conflict(DockerHost, "Remove it, or add its value to retiredDockerHosts.");
        }

        var needed = declaration.Name == EnginePipeDeclaration.DefaultName ? null : declaration.DockerHost;
        return former == needed
            ? []
            : [Change(needed is null ? $"remove the user variable {DockerHost}" : $"set the user variable {DockerHost} to {needed}", DockerHost, former, needed)];
    }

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
