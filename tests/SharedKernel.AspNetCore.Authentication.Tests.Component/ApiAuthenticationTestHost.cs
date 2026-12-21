using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Disposable service provider that exposes the options and services registered by the API security extensions.</summary>
internal sealed class ApiAuthenticationTestHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    private ApiAuthenticationTestHost(ServiceProvider provider)
    {
        _provider = provider;
    }

    /// <summary>Gets the JWT bearer options registered for the default bearer scheme.</summary>
    public JwtBearerOptions BearerOptions => _provider
        .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
        .Get(JwtBearerDefaults.AuthenticationScheme);

    /// <summary>Gets the registered claims transformation that maps roles to permission claims.</summary>
    public IClaimsTransformation ClaimsTransformation => _provider.GetRequiredService<IClaimsTransformation>();

    /// <summary>Gets the configured authorization options, including the fallback policy.</summary>
    public AuthorizationOptions AuthorizationOptions => _provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

    /// <summary>Checks whether an authentication scheme provider exists and has the default JWT bearer scheme registered.</summary>
    /// <returns><see langword="true" /> when the bearer scheme is registered.</returns>
    public async ValueTask<bool> HasBearerAuthenticationScheme()
    {
        var schemeProvider = _provider.GetService<IAuthenticationSchemeProvider>();

        return schemeProvider is not null
            && await schemeProvider.GetSchemeAsync(JwtBearerDefaults.AuthenticationScheme).ConfigureAwait(false) is not null;
    }

    /// <summary>Builds a host by registering bearer authentication through <c>AddApiBearerAuthentication</c>.</summary>
    /// <param name="configuration">The configuration holding authority and issuer settings.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="audience">The required token audience.</param>
    /// <param name="permissionsByRole">The permissions granted to each role.</param>
    /// <returns>The built host.</returns>
    public static ApiAuthenticationTestHost Create(
        IConfiguration configuration,
        TestHostEnvironment environment,
        string audience,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> permissionsByRole)
    {
        var services = new ServiceCollection();
        services.AddApiBearerAuthentication(configuration, environment, audience, permissionsByRole);
        return new ApiAuthenticationTestHost(services.BuildServiceProvider());
    }

    /// <summary>The authority and issuer of the test identity provider.</summary>
    public const string Authority = "https://identity.example.test/realms/example";

    /// <summary>The audience that the admin API requires.</summary>
    public const string AdminAudience = "admin-api";

    /// <summary>Creates the host environment of this test project, in production unless a name is given.</summary>
    /// <param name="environmentName">The environment name, or <see langword="null" /> to keep the default.</param>
    public static TestHostEnvironment HostEnvironment(string? environmentName = null) =>
        environmentName is null
            ? new TestHostEnvironment("SharedKernel.AspNetCore.Authentication.Tests.Component")
            : new TestHostEnvironment("SharedKernel.AspNetCore.Authentication.Tests.Component") { EnvironmentName = environmentName };

    /// <summary>Builds the host of an admin API that trusts <see cref="Authority" /> and grants the given permissions.</summary>
    /// <param name="permissionsByRole">The permissions granted to each role, or <see langword="null" /> for none.</param>
    public static ApiAuthenticationTestHost ForAdminApi(IReadOnlyDictionary<string, IReadOnlyCollection<string>>? permissionsByRole = null) =>
        ForAdminApi(ApiAuthenticationTestConfiguration.Create(Authority, Authority), HostEnvironment(), permissionsByRole);

    /// <summary>Builds the host of an admin API from the given configuration and environment.</summary>
    /// <param name="configuration">The configuration holding authority and issuer settings.</param>
    /// <param name="environment">The host environment, or <see langword="null" /> for the test project's default.</param>
    /// <param name="permissionsByRole">The permissions granted to each role, or <see langword="null" /> for none.</param>
    public static ApiAuthenticationTestHost ForAdminApi(
        IConfiguration configuration,
        TestHostEnvironment? environment = null,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>>? permissionsByRole = null) =>
        Create(configuration, environment ?? HostEnvironment(), AdminAudience, permissionsByRole ?? new Dictionary<string, IReadOnlyCollection<string>>());

    /// <summary>Clones the bearer validation parameters and makes them trust <paramref name="signingKey" />.</summary>
    /// <param name="signingKey">The key that signed the token under test.</param>
    public TokenValidationParameters ParametersTrusting(SecurityKey signingKey)
    {
        var parameters = BearerOptions.TokenValidationParameters.Clone();
        parameters.IssuerSigningKey = signingKey;
        return parameters;
    }

    /// <summary>Builds a host through <c>AddApiSecurity</c> with bearer authentication registration turned off, so only authorization is configured.</summary>
    /// <param name="permissionsByRole">The permissions granted to each role.</param>
    /// <returns>The built host.</returns>
    public static ApiAuthenticationTestHost CreateAuthorizationOnly(
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> permissionsByRole)
    {
        var services = new ServiceCollection();
        services.AddApiSecurity(
            ApiAuthenticationTestConfiguration.Create(string.Empty, string.Empty),
            new TestHostEnvironment("SharedKernel.AspNetCore.Authentication.Tests.Component"),
            "test-api",
            permissionsByRole,
            registerBearerAuthentication: false);
        return new ApiAuthenticationTestHost(services.BuildServiceProvider());
    }

    /// <summary>Builds a host through <c>AddApiSecurity</c> with its default settings, letting the extension decide whether to register bearer authentication.</summary>
    /// <param name="configuration">The configuration holding authority and issuer settings.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="audience">The required token audience.</param>
    /// <param name="permissionsByRole">The permissions granted to each role.</param>
    /// <returns>The built host.</returns>
    public static ApiAuthenticationTestHost CreateImplicitSecurity(
        IConfiguration configuration,
        TestHostEnvironment environment,
        string audience,
        IReadOnlyDictionary<string, IReadOnlyCollection<string>> permissionsByRole)
    {
        var services = new ServiceCollection();
        services.AddApiSecurity(configuration, environment, audience, permissionsByRole);
        return new ApiAuthenticationTestHost(services.BuildServiceProvider());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
    }
}
