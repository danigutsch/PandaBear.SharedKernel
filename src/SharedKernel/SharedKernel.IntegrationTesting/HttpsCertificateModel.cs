using System.Diagnostics.CodeAnalysis;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.IntegrationTesting;

/// <summary>Reads how a resource receives its HTTPS certificate, without starting it.</summary>
[Experimental("ASPIRECERTIFICATES001")]
public static class HttpsCertificateModel
{
    /// <summary>Runs the resource's only certificate callback as a run would, with files named <c>/certs/example.*</c>.</summary>
    /// <param name="resource">The resource.</param>
    /// <param name="password">The password of the key, or <see langword="null"/> for a key without one.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>The environment variables that the callback sets, by name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resource"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The resource has no certificate callback or several.</exception>
    public static async Task<IReadOnlyDictionary<string, object>> EvaluateEnvironment(IResource resource, ParameterResource? password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var variables = new Dictionary<string, object>(StringComparer.Ordinal);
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
            CancellationToken = ct,
        };
        await resource.Annotations.OfType<HttpsCertificateConfigurationCallbackAnnotation>().Single().Callback(context).ConfigureAwait(false);
        return variables;
    }
}
