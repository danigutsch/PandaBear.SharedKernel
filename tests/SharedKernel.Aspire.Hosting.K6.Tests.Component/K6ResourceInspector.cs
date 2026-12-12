using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.K6.Tests.Component;

/// <summary>Reads a K6 resource's command-line arguments and environment in tests.</summary>
internal static class K6ResourceInspector
{
    /// <summary>
    /// Collects the command-line arguments without resolving them: the k6 integration of the Aspire 17 toolkit adds an argument
    /// that refers to an endpoint, and resolving it waits for an orchestrator that a model test does not start.
    /// </summary>
    /// <param name="resource">The resource to evaluate.</param>
    /// <param name="ct">The test cancellation token.</param>
    /// <returns>The literal arguments and the unresolved argument values, in order.</returns>
    internal static async Task<IReadOnlyList<object>> UnresolvedArguments(IResource resource, CancellationToken ct)
    {
        var arguments = new List<object>();
        var context = new CommandLineArgsCallbackContext(arguments, resource, ct);
        foreach (var annotation in resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return arguments;
    }

    /// <summary>Collects the environment values without resolving endpoints, which need a running orchestrator.</summary>
    internal static async Task<Dictionary<string, object>> UnresolvedEnvironment(IResource resource)
    {
        var variables = new Dictionary<string, object>();
        var context = new EnvironmentCallbackContext(new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), resource, variables);
        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return variables;
    }
}
