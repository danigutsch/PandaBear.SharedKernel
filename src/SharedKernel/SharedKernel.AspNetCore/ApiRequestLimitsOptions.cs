namespace SharedKernel.AspNetCore;

/// <summary>Kestrel limits applied by <see cref="ApiRequestLimits.ConfigureApiRequestLimits"/>.</summary>
public sealed class ApiRequestLimitsOptions
{
    /// <summary>Gets or sets the largest request body in bytes. The default is 8 MiB.</summary>
    public long MaxRequestBodyBytes { get; set; } = 8 * 1024 * 1024;

    /// <summary>Gets or sets the slowest accepted request body rate in bytes per second. The default is 1024.</summary>
    public double MinRequestBodyBytesPerSecond { get; set; } = 1_024;

    /// <summary>Gets or sets how long a request body may stay below <see cref="MinRequestBodyBytesPerSecond"/> before the connection closes. The default is 5 seconds.</summary>
    public TimeSpan MinRequestBodyGracePeriod { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets how long the server waits for the request headers. The default is 30 seconds.</summary>
    public TimeSpan RequestHeadersTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how long an idle connection stays open. The default is 130 seconds.</summary>
    public TimeSpan KeepAliveTimeout { get; set; } = TimeSpan.FromSeconds(130);
}
