using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.ServiceDiscovery;
using OpenTelemetry;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using SharedKernel.Observability;

namespace SharedKernel.ServiceDefaults;

/// <summary>
/// Aspire service defaults for SharedKernel hosts. They follow the Aspire service-defaults contract (OpenTelemetry, health checks, service
/// discovery and HTTP resilience from one <c>AddServiceDefaults</c> call, and <c>/health</c> plus <c>/alive</c> from one
/// <c>MapDefaultEndpoints</c> call) and route telemetry through the SharedKernel privacy baseline. The methods are named
/// <see cref="AddApplicationDefaults{TBuilder}"/> and <see cref="MapHealthEndpoints"/> because the template declares <c>AddServiceDefaults</c>
/// and <c>MapDefaultEndpoints</c> in <c>Microsoft.Extensions.Hosting</c>: a host that keeps a template project would otherwise get an
/// ambiguous call or bind to the template.
/// </summary>
public static class ServiceDefaultsExtensions
{
    /// <summary>The tag of the health checks that the liveness endpoint runs. Tag a check with it only when a failure means the process must be restarted.</summary>
    public const string LiveTag = "live";

    private const string OtlpEndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string SelfCheckName = "self";
    private const string StoppingCheckName = "stopping";

    /// <summary>
    /// Adds the service defaults: for every <see cref="HttpClient"/> the standard resilience handler, changed by
    /// <see cref="ServiceDefaultsOptions.ConfigureResilience"/> and never retrying unsafe HTTP methods, unless
    /// <see cref="ServiceDefaultsOptions.AddResilience"/> is off, then one service discovery handler inside it; OpenTelemetry logs, metrics
    /// and traces through <see cref="ObservabilityBuilderExtensions.AddObservability{TBuilder}"/> (privacy processors included) and
    /// every SharedKernel meter and activity source (the <c>SharedKernel.HttpClients</c> outcome source among them), an OTLP exporter only
    /// when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set, and a liveness check named <c>self</c> tagged <see cref="LiveTag"/>. Requests to
    /// the health and liveness paths are not traced. Service discovery resolves a service name only to the schemes in
    /// <see cref="ServiceDefaultsOptions.AllowedServiceSchemes"/>: by default every scheme in Development and only <c>https</c>
    /// elsewhere. A web host refuses what <see cref="ServiceDefaultsOptions.RefusalWhileStopping"/> names once the host signals that the
    /// application is stopping, in front of the application's own middleware, and a readiness check named <c>stopping</c> is unhealthy
    /// from then on.
    /// </summary>
    /// <typeparam name="TBuilder">The host builder type.</typeparam>
    /// <param name="builder">The host builder.</param>
    /// <param name="configure">Changes the default settings.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A health path does not start with <c>/</c>, both paths are the same, a health host is empty or contains white space, a health
    /// port is not between 1 and 65535, the health cache duration is negative, an allowed service scheme is not a URI scheme name, or
    /// the refusal while stopping is not a value of <see cref="StoppingRefusal"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">A value of the <see cref="ServiceDefaultsOptions.SectionName"/> section cannot be read.</exception>
    /// <remarks>
    /// The deployment-owned settings are read from the <see cref="ServiceDefaultsOptions.SectionName"/> configuration section first, and
    /// <paramref name="configure"/> runs on the result, so code can add to or replace what configuration set.
    /// The privacy processors are registered before the OTLP exporter, so they run first. Exceptions are not recorded on request spans;
    /// their messages can carry personal data. These are the HttpClient defaults of the host: do not add a second resilience or service
    /// discovery handler to every client, which would nest the pipelines. The refusal is a startup filter: startup filters that were
    /// registered before this call put their middleware in front of it, so call this method before registering others.
    /// </remarks>
    public static TBuilder AddApplicationDefaults<TBuilder>(this TBuilder builder, Action<ServiceDefaultsOptions>? configure = null)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new ServiceDefaultsOptions();
        ServiceDefaultsSettings.Apply(builder.Configuration, options);
        configure?.Invoke(options);
        if (Problem(options) is { } problem)
        {
            throw new ArgumentException(problem, nameof(configure));
        }

        builder.Services.AddSingleton(options);

        builder.Services.AddServiceDiscovery();
        string[] schemes = options.AllowedServiceSchemes.Count > 0
            ? [.. options.AllowedServiceSchemes.Distinct(StringComparer.OrdinalIgnoreCase)]
            : builder.Environment.IsDevelopment() ? [] : [Uri.UriSchemeHttps];
        if (schemes.Length > 0)
        {
            builder.Services.Configure<ServiceDiscoveryOptions>(discovery =>
            {
                discovery.AllowAllSchemes = false;
                discovery.AllowedSchemes = schemes;
            });
        }

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            if (options.AddResilience)
            {
                http.AddStandardResilienceHandler(resilience =>
                {
                    options.ConfigureResilience?.Invoke(resilience);
                    resilience.Retry.DisableForUnsafeHttpMethods();
                });
            }

            http.AddServiceDiscovery();
        });

        builder.AddObservability();
        var sensitive = options.SensitiveTelemetryAttributes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        builder.AddTelemetryPrivacy(sensitive.Count == 0 ? null : sensitive.Contains);
        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddInstrumentation())
            .WithTracing(tracing => tracing
                .AddSource(builder.Environment.ApplicationName)
                .AddAspNetCoreInstrumentation(instrumentation => instrumentation.Filter = context => !IsHealthRequest(context, options))
                .AddHttpClientInstrumentation()
                .AddInstrumentation());
        builder.Services.PostConfigureAll<AspNetCoreTraceInstrumentationOptions>(static instrumentation => instrumentation.RecordException = false);

        if (!string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointVariable]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        var health = builder.Services.AddHealthChecks().AddCheck(SelfCheckName, static () => HealthCheckResult.Healthy(), [LiveTag]);
        if (options.RefusalWhileStopping != StoppingRefusal.None)
        {
            var refusal = options.RefusalWhileStopping;
            health.Add(new HealthCheckRegistration(
                StoppingCheckName,
                static services => new StoppingHealthCheck(services.GetRequiredService<IHostApplicationLifetime>()),
                failureStatus: null,
                tags: null));
            builder.Services.AddSingleton<IStartupFilter>(services =>
                new StoppingRefusalStartupFilter(services.GetRequiredService<IHostApplicationLifetime>(), refusal));
        }

        return builder;
    }

    /// <summary>
    /// Maps the readiness endpoint (<see cref="ServiceDefaultsOptions.HealthPath"/>, every check) and the liveness endpoint
    /// (<see cref="ServiceDefaultsOptions.AlivePath"/>, checks tagged <see cref="LiveTag"/>), as <see cref="ServiceDefaultsOptions.Exposure"/>
    /// allows. They allow anonymous requests, forbid caching and answer only the overall status as plain text (<c>Healthy</c>,
    /// <c>Degraded</c> or <c>Unhealthy</c>), never a check name, an exception or a dependency detail. They answer only on the listener
    /// ports in <see cref="ServiceDefaultsOptions.HealthPorts"/> and only requests for the hosts in
    /// <see cref="ServiceDefaultsOptions.HealthHosts"/>, when those are set, and reuse a report for
    /// <see cref="ServiceDefaultsOptions.HealthCacheDuration"/>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><see cref="AddApplicationDefaults{TBuilder}"/> was not called.</exception>
    /// <remarks>
    /// The default exposure is <see cref="HealthEndpointExposure.Always"/>: an Aspire AppHost's <c>WithHttpHealthCheck("/health")</c> and
    /// <c>WaitFor</c> need the endpoint in whatever environment the project runs, and container orchestrators probe production hosts.
    /// For the same reason the endpoints answer on every listener and for every host unless the settings narrow them: whatever probes
    /// the host has to be pointed at the chosen listener first.
    /// </remarks>
    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.Services.GetService<ServiceDefaultsOptions>()
            ?? throw new InvalidOperationException($"Call {nameof(AddApplicationDefaults)} on the builder before mapping the health endpoints.");
        if (options.Exposure == HealthEndpointExposure.DevelopmentOnly && !app.Environment.IsDevelopment())
        {
            return app;
        }

        MapHealthEndpoint(app, options.HealthPath, predicate: null, options);
        MapHealthEndpoint(app, options.AlivePath, static registration => registration.Tags.Contains(LiveTag), options);
        return app;
    }

    // What MapHealthChecks does, with a listener check in front of the middleware and, when asked for, a report cache behind it.
    private static void MapHealthEndpoint(
        WebApplication app,
        string path,
        Func<HealthCheckRegistration, bool>? predicate,
        ServiceDefaultsOptions options)
    {
        var branch = ((IEndpointRouteBuilder)app).CreateApplicationBuilder();
        if (options.HealthPorts.Count > 0)
        {
            int[] ports = [.. options.HealthPorts];
            branch.Use(next => async context => await (ports.Contains(context.Connection.LocalPort) ? next(context) : NotFound(context)).ConfigureAwait(false));
        }

        var healthOptions = Options.Create(CreateHealthCheckOptions(predicate));
        if (options.HealthCacheDuration > TimeSpan.Zero)
        {
            var cached = new CachedHealthCheckService(
                app.Services.GetRequiredService<HealthCheckService>(),
                options.HealthCacheDuration,
                app.Services.GetService<TimeProvider>() ?? TimeProvider.System);
            branch.UseMiddleware<HealthCheckMiddleware>(healthOptions, cached);
        }
        else
        {
            branch.UseMiddleware<HealthCheckMiddleware>(healthOptions);
        }

        var endpoint = app.Map(path, branch.Build()).WithDisplayName("Health checks").AllowAnonymous();
        if (options.HealthHosts.Count > 0)
        {
            endpoint.RequireHost([.. options.HealthHosts]);
        }
    }

    private static Task NotFound(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }

    private static string? Problem(ServiceDefaultsOptions options)
    {
        if (!IsPath(options.HealthPath) || !IsPath(options.AlivePath))
        {
            return "The health and liveness paths must start with '/' and contain no white space.";
        }

        if (options.HealthHosts.Any(static host => string.IsNullOrWhiteSpace(host) || host.AsSpan().ContainsAnyWhiteSpace()))
        {
            return "A health host must not be empty or contain white space.";
        }

        if (options.HealthPorts.Any(static port => port is < 1 or > 65535))
        {
            return "A health port must be between 1 and 65535.";
        }

        if (options.HealthCacheDuration < TimeSpan.Zero)
        {
            return "The health cache duration must not be negative.";
        }

        if (options.AllowedServiceSchemes.Any(static scheme => !Uri.CheckSchemeName(scheme)))
        {
            return "An allowed service scheme must be a URI scheme name such as 'https'.";
        }

        if (!Enum.IsDefined(options.RefusalWhileStopping))
        {
            return "The refusal while stopping must be a value of StoppingRefusal.";
        }

        return string.Equals(options.HealthPath, options.AlivePath, StringComparison.OrdinalIgnoreCase)
            ? "The health and liveness paths must differ."
            : null;
    }

    private static bool IsPath(string? path) => path is { Length: > 1 } && path[0] == '/' && !path.AsSpan().ContainsAnyWhiteSpace();

    private static bool IsHealthRequest(HttpContext context, ServiceDefaultsOptions options) =>
        context.Request.Path.StartsWithSegments(options.HealthPath, StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments(options.AlivePath, StringComparison.OrdinalIgnoreCase);

    private static HealthCheckOptions CreateHealthCheckOptions(Func<HealthCheckRegistration, bool>? predicate) => new()
    {
        AllowCachingResponses = false,
        Predicate = predicate,
        ResponseWriter = WriteStatus,
    };

    private static async Task WriteStatus(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync(report.Status.ToString(), context.RequestAborted).ConfigureAwait(false);
    }
}
