#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Collects the environment variables of a resource before Aspire resolves them, so a test sees which reference each one holds.</summary>
internal static class ResourceVariables
{
    /// <summary>Runs the resource's environment callbacks.</summary>
    /// <param name="execution">Whether the AppHost runs or publishes.</param>
    /// <param name="resource">The resource.</param>
    /// <returns>The unresolved values by variable name.</returns>
    internal static async Task<IReadOnlyDictionary<string, object>> Of(DistributedApplicationExecutionContext execution, ContainerResource resource)
    {
        Dictionary<string, object> variables = [];
        var context = new EnvironmentCallbackContext(execution, resource, variables, TestContext.Current.CancellationToken);
        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return variables;
    }

    /// <summary>Runs the resource's argument callbacks.</summary>
    /// <param name="resource">The resource.</param>
    /// <returns>The arguments that are plain text.</returns>
    internal static async Task<string[]> Arguments(ContainerResource resource)
    {
        List<object> arguments = [];
        var context = new CommandLineArgsCallbackContext(arguments, resource, TestContext.Current.CancellationToken);
        foreach (var annotation in resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        return [.. arguments.OfType<string>()];
    }

    /// <summary>Runs the resource's certificate callback with files named <c>/certs/example.*</c>.</summary>
    /// <param name="resource">The resource.</param>
    /// <param name="password">The password of the key, or <see langword="null"/> for a plain key.</param>
    /// <returns>The unresolved values by variable name.</returns>
    internal static async Task<IReadOnlyDictionary<string, object>> WithCertificate(ContainerResource resource, ParameterResource? password)
    {
        Dictionary<string, object> variables = [];
        var context = new HttpsCertificateConfigurationCallbackAnnotationContext
        {
            ExecutionContext = new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
            Resource = resource,
            Arguments = [],
            EnvironmentVariables = variables,
            CertificatePath = ReferenceExpression.Create($"/certs/example.crt"),
            KeyPath = ReferenceExpression.Create($"/certs/example.key"),
            CertificateWithKeyPath = ReferenceExpression.Create($"/certs/example.pem"),
            PfxPath = ReferenceExpression.Create($"/certs/example.pfx"),
            Password = password,
            CancellationToken = TestContext.Current.CancellationToken,
        };
        await resource.Annotations.OfType<HttpsCertificateConfigurationCallbackAnnotation>().ShouldHaveSingleItem().Callback(context);
        return variables;
    }
}
