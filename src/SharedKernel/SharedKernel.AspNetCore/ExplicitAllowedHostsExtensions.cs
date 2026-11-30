using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore;

/// <summary>
/// Makes a web host refuse to start outside Development while its host filter accepts every <c>Host</c> header:
/// <code>
/// builder.RequireExplicitAllowedHosts();
/// </code>
/// </summary>
/// <remarks>
/// The check has no host-specific rule. A deployment either lists the host names in <see cref="AllowedHostsKey"/> or states in
/// <see cref="AllowAnyHostKey"/> that another component validates the header first.
/// </remarks>
public static class ExplicitAllowedHostsExtensions
{
    /// <summary>The configuration key of the semicolon-separated host names the ASP.NET Core host filter accepts.</summary>
    public const string AllowedHostsKey = "AllowedHosts";

    /// <summary>The configuration key that, when <c>true</c>, accepts a host filter that allows every host.</summary>
    public const string AllowAnyHostKey = "Security:HostFiltering:AllowAnyHost";

    /// <summary>
    /// Checks <see cref="HostFilteringOptions"/> when the host starts, in every environment except Development. The host fails with
    /// <see cref="OptionsValidationException"/> when <see cref="AllowedHostsKey"/> is missing, empty or contains an entry that accepts
    /// every host (<c>*</c>, <c>0.0.0.0</c> or <c>[::]</c>), unless <see cref="AllowAnyHostKey"/> is <c>true</c>. A value of
    /// <see cref="AllowAnyHostKey"/> that is neither <c>true</c> nor <c>false</c> fails the same way.
    /// </summary>
    /// <remarks>
    /// The check reads the host filter options that the web host defaults fill from <see cref="AllowedHostsKey"/>, so it also covers
    /// a list set in code. A host built without those defaults has an empty list and must fill
    /// <see cref="HostFilteringOptions.AllowedHosts"/> itself. Calling this more than once is harmless.
    /// </remarks>
    /// <typeparam name="TBuilder">The host builder type.</typeparam>
    /// <param name="builder">The host builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static TBuilder RequireExplicitAllowedHosts<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (builder.Environment.IsDevelopment())
        {
            return builder;
        }

        builder.Services.AddOptions<HostFilteringOptions>().ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<HostFilteringOptions>, ExplicitAllowedHostsValidator>());
        return builder;
    }
}
