using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// A small long-running process that Aspire's orchestrator runs as several replicas, as it runs a .NET program with
/// <c>WithReplicas</c>. Aspire gives replicas only to .NET program resources, so the executable says it is one.
/// </summary>
/// <param name="name">The resource name.</param>
/// <param name="command">The command.</param>
/// <param name="workingDirectory">The working directory.</param>
#pragma warning disable ASPIREPROJECTS001 // The replica naming of Aspire's orchestrator keys on this experimental marker interface.
internal sealed class ReplicatedProcess(string name, string command, string workingDirectory)
    : ExecutableResource(name, command, workingDirectory), IDotnetProgramResource
#pragma warning restore ASPIREPROJECTS001
{
    /// <summary>Adds the process with its replicas; each replica writes one line with its own number, then waits; its health check is always healthy or never.</summary>
    /// <param name="builder">The test builder.</param>
    /// <param name="name">The resource name.</param>
    /// <param name="line">The line each replica writes.</param>
    /// <param name="replicas">The number of replicas.</param>
    /// <param name="healthy">Whether its health check reports healthy.</param>
    internal static void Add(IDistributedApplicationTestingBuilder builder, string name, string line, int replicas, bool healthy)
    {
        var check = name + "-check";
        _ = builder.Services.AddHealthChecks().AddCheck(check, () => healthy ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
        var resource = OperatingSystem.IsWindows()
            ? new ReplicatedProcess(name, "cmd", Environment.CurrentDirectory)
            : new ReplicatedProcess(name, "sh", Environment.CurrentDirectory);
        var process = builder.AddResource(resource).WithAnnotation(new ReplicaAnnotation(replicas)).WithHealthCheck(check);
        _ = OperatingSystem.IsWindows()
            ? process.WithArgs("/c", $"echo {line} %RANDOM% & ping -n 600 127.0.0.1 >nul")
            : process.WithArgs("-c", $"echo {line} $$; sleep 600");
    }
}
