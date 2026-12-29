using Microsoft.Extensions.Http.Resilience;

namespace SharedKernel.ServiceDefaults;

/// <summary>Settings of <see cref="ServiceDefaultsExtensions.AddApplicationDefaults{TBuilder}"/>.</summary>
public sealed class ServiceDefaultsOptions
{
    /// <summary>
    /// The configuration section that <see cref="ServiceDefaultsExtensions.AddApplicationDefaults{TBuilder}"/> reads the
    /// deployment-owned settings from before its callback runs: <c>ServiceDefaults</c>.
    /// </summary>
    public const string SectionName = "ServiceDefaults";

    /// <summary>Gets or sets the path of the readiness endpoint, which runs every health check. The default is <c>/health</c>.</summary>
    public string HealthPath { get; set; } = "/health";

    /// <summary>
    /// Gets or sets the path of the liveness endpoint, which runs only the checks tagged <see cref="ServiceDefaultsExtensions.LiveTag"/>.
    /// The default is <c>/alive</c>.
    /// </summary>
    public string AlivePath { get; set; } = "/alive";

    /// <summary>Gets or sets when the health endpoints are mapped. The default is <see cref="HealthEndpointExposure.Always"/>.</summary>
    public HealthEndpointExposure Exposure { get; set; } = HealthEndpointExposure.Always;

    /// <summary>
    /// Gets the host names, with an optional port, that a request must be addressed to for the health endpoints to answer it, in the
    /// form of <c>RequireHost</c>: <c>internal.example.test</c>, <c>*.example.test</c>, <c>*:8081</c> or <c>internal.example.test:8081</c>.
    /// Empty, the default, accepts any host. Read from <c>ServiceDefaults:HealthHosts</c>.
    /// </summary>
    /// <remarks>
    /// The match uses the <c>Host</c> header, which the client writes. Rely on it only where something in front of the host fixes or
    /// filters that header; use <see cref="HealthPorts"/> to bind the endpoints to a listener.
    /// </remarks>
    public IList<string> HealthHosts { get; } = [];

    /// <summary>
    /// Gets the local ports of the listeners that the health endpoints answer on; a request that arrived on another port gets 404.
    /// Empty, the default, answers on every listener. Read from <c>ServiceDefaults:HealthPorts</c>.
    /// </summary>
    /// <remarks>
    /// The port is that of the connection, not of the <c>Host</c> header, so a client cannot choose it. The host must listen on the
    /// port, and whatever probes the host must be pointed at it.
    /// </remarks>
    public ISet<int> HealthPorts { get; } = new HashSet<int>();

    /// <summary>
    /// Gets or sets how long one health report answers later requests to the same endpoint. While a report is younger, and while the
    /// checks are still running, a request does not start them again. <see cref="TimeSpan.Zero"/>, the default, runs the checks for
    /// every request. Read from <c>ServiceDefaults:HealthCacheDuration</c>.
    /// </summary>
    public TimeSpan HealthCacheDuration { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// Gets or sets what a web host refuses with <c>503 Service Unavailable</c> once the host signals that the application is stopping.
    /// The default is <see cref="StoppingRefusal.NewConnections"/>; <see cref="StoppingRefusal.None"/> turns it off. Read from
    /// <c>ServiceDefaults:RefusalWhileStopping</c>.
    /// </summary>
    /// <remarks>
    /// A client that loses its long-lived connection when the application starts to stop, a Blazor circuit or a SignalR client for
    /// example, reconnects at once, and the server still accepts connections until the stopping callbacks have returned. Nothing closes
    /// a connection that is accepted then, so the host would wait for its shutdown timeout. A refused client retries and reaches the
    /// next instance.
    /// </remarks>
    public StoppingRefusal RefusalWhileStopping { get; set; } = StoppingRefusal.NewConnections;

    /// <summary>
    /// Gets the URI schemes that service discovery may resolve a service name to, such as <c>https</c> and <c>http</c>. Empty, the
    /// default, allows every scheme in Development and only <c>https</c> in any other environment, so a client address such as
    /// <c>https+http://catalog</c> does not fall back to an unencrypted endpoint there. Read from
    /// <c>ServiceDefaults:AllowedServiceSchemes</c>.
    /// </summary>
    /// <remarks>
    /// List <c>https</c> and <c>http</c> where the platform encrypts the traffic between services itself and the services speak plain
    /// HTTP to it. The list replaces the default; it is not added to it.
    /// </remarks>
    public IList<string> AllowedServiceSchemes { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether every <see cref="HttpClient"/> gets the standard resilience handler (retries, circuit breaker,
    /// timeouts). The default is <see langword="true"/>.
    /// </summary>
    public bool AddResilience { get; set; } = true;

    /// <summary>
    /// Gets or sets a change to the standard resilience options shared by every <see cref="HttpClient"/>, such as fewer retries or a
    /// predicate that leaves some answers alone; <see langword="null"/> keeps the standard options. Retries of unsafe HTTP methods stay
    /// off after it runs, even when it replaces the retry predicate. It is not used when <see cref="AddResilience"/> is off.
    /// </summary>
    public Action<HttpStandardResilienceOptions>? ConfigureResilience { get; set; }

    /// <summary>
    /// Gets the host-owned telemetry attribute names, compared without case, that the privacy processors remove on top of the shared
    /// SharedKernel baseline. They can only add names; they cannot permit a name the baseline removes.
    /// </summary>
    public ISet<string> SensitiveTelemetryAttributes { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
