using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Adds the Google Analytics 4 Measurement Protocol as a conversion target when its connection string is present.</summary>
public static class Ga4ConversionBuilderExtensions
{
    /// <summary>The connection name <see cref="AddGa4"/> reads by default: <c>ConnectionStrings:ga4</c>.</summary>
    public const string DefaultConnectionName = "ga4";

    /// <summary>
    /// The name of the <c>HttpClient</c> that sends events to Google. It gets the host's HTTP client defaults, such as the resilience
    /// and telemetry of the service defaults; configure it further with <c>services.AddHttpClient(HttpClientName)</c>.
    /// </summary>
    public const string HttpClientName = "SharedKernel.AspNetCore.Conversions.Ga4";

    /// <summary>
    /// Adds the Google Analytics 4 Measurement Protocol as a conversion target when the connection string
    /// <c>ConnectionStrings:{connectionName}</c> is present, in the form <c>MeasurementId=&lt;G-...&gt;;ApiSecret=&lt;secret&gt;</c>,
    /// with <c>;Region=EU</c> to send to <see cref="Ga4ConversionTargetOptions.EuEndpoint"/>. Without it, or when it is blank, nothing is
    /// added. This supplements the Google tag on the page and does not replace it.
    /// </summary>
    /// <param name="builder">The conversion builder.</param>
    /// <param name="connectionName">The connection name, <see cref="DefaultConnectionName"/> by default; it is also the target's name.</param>
    /// <param name="configure">Further settings, or <see langword="null"/>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionName"/> is blank.</exception>
    /// <remarks>
    /// When it adds the target, it also declares the processing in the privacy catalog: category <see cref="ConsentCategory.Analytics"/>
    /// with Google as a processor outside the EU and Brazil, which needs consent. An <see cref="Ga4ConversionTargetOptions.Endpoint"/>
    /// set in <paramref name="configure"/> wins over the region of the connection string. A connection string that is present is checked when
    /// the host starts: an invalid one stops the host with an <see cref="OptionsValidationException"/> that names the key and never
    /// repeats the value. The client's logged header values are redacted. Google's API requires the secret in the request address, so
    /// keep HTTP client instrumentation from recording the query string.
    /// </remarks>
    public static ConversionBuilder AddGa4(this ConversionBuilder builder, string connectionName = DefaultConnectionName, Action<Ga4ConversionTargetOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        var connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return builder;
        }

        var services = builder.Services;
        services.AddProcessingDeclaration(Ga4PrivacyDeclaration.Create());
        services.AddOptions<Ga4ConversionTargetOptions>(connectionName)
            .Configure(options =>
            {
                options.ConnectionString = connectionString;
                options.Eu = Ga4Connection.Parse(connectionString) is { Eu: true };
            })
            .ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(connectionName, configure);
        }

        services.AddSingleton<IValidateOptions<Ga4ConversionTargetOptions>>(new Ga4ConversionTargetOptionsValidator(connectionName));
        services.AddHttpClient(HttpClientName).RedactLoggedHeaders(static _ => true);
        return builder.AddTarget(serviceProvider => Ga4ConversionTarget.Create(serviceProvider, connectionName));
    }
}
