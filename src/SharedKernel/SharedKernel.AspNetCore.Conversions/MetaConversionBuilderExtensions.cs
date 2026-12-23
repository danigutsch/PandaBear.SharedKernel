using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Adds Meta's Conversions API as a conversion target when its connection string is present.</summary>
public static class MetaConversionBuilderExtensions
{
    /// <summary>The connection name <see cref="AddMeta"/> reads by default: <c>ConnectionStrings:meta</c>.</summary>
    public const string DefaultConnectionName = "meta";

    /// <summary>
    /// The name of the <c>HttpClient</c> that sends events to Meta. It gets the host's HTTP client defaults, such as the resilience
    /// and telemetry of the service defaults; configure it further with <c>services.AddHttpClient(HttpClientName)</c>.
    /// </summary>
    public const string HttpClientName = "SharedKernel.AspNetCore.Conversions.Meta";

    /// <summary>
    /// Adds Meta's Conversions API as a conversion target when the connection string <c>ConnectionStrings:{connectionName}</c> is
    /// present, in the form <c>DatasetId=&lt;pixel id&gt;;AccessToken=&lt;token&gt;</c>. Without it, or when it is blank, nothing is added.
    /// </summary>
    /// <param name="builder">The conversion builder.</param>
    /// <param name="connectionName">The connection name, <see cref="DefaultConnectionName"/> by default; it is also the target's name.</param>
    /// <param name="configure">Further settings, or <see langword="null"/>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionName"/> is blank.</exception>
    /// <remarks>
    /// When it adds the target, it also declares the processing in the privacy catalog: category <see cref="ConsentCategory.Marketing"/>
    /// with Meta as a processor outside the EU and Brazil, which needs consent. A connection string that is present is checked when the
    /// host starts: an invalid one stops the host with an <see cref="OptionsValidationException"/> that names the key and never repeats
    /// the value. The access token is sent in the request body, and the client's logged header values are redacted.
    /// </remarks>
    public static ConversionBuilder AddMeta(this ConversionBuilder builder, string connectionName = DefaultConnectionName, Action<MetaConversionTargetOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);

        var connectionString = builder.Configuration.GetConnectionString(connectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return builder;
        }

        var services = builder.Services;
        services.AddProcessingDeclaration(MetaPrivacyDeclaration.Create());
        services.AddOptions<MetaConversionTargetOptions>(connectionName)
            .Configure(options => options.ConnectionString = connectionString)
            .ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(connectionName, configure);
        }

        services.AddSingleton<IValidateOptions<MetaConversionTargetOptions>>(new MetaConversionTargetOptionsValidator(connectionName));
        services.AddHttpClient(HttpClientName).RedactLoggedHeaders(static _ => true);
        return builder.AddTarget(serviceProvider => MetaConversionTarget.Create(serviceProvider, connectionName));
    }
}
