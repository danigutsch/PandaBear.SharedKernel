using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SharedKernel.Testing;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>
/// An API host whose role to permission maps come from <c>AddRolePermissions</c>, with bearer authentication, the package's permission
/// policies and one endpoint per permission, named like the permission.
/// </summary>
internal sealed class RolePermissionHost : IAsyncDisposable
{
    /// <summary>The configuration section of the orders map.</summary>
    public const string OrdersSection = "Orders:RolePermissions";
    /// <summary>The configuration section of the catalog map.</summary>
    public const string CatalogSection = "Catalog:RolePermissions";

    private const string Audience = "test-api";
    private const string OrdersScheme = "OrdersBearer";
    private const string CatalogScheme = "CatalogBearer";

    private static readonly Dictionary<string, IReadOnlyCollection<string>> OrdersDefaults = new(StringComparer.Ordinal)
    {
        ["admin"] = ["orders.read", "orders.write"],
        ["reader"] = ["orders.read"]
    };

    private static readonly Dictionary<string, IReadOnlyCollection<string>> CatalogDefaults = new(StringComparer.Ordinal)
    {
        ["admin"] = ["catalog.write"]
    };

    private readonly WebApplication _app;

    private RolePermissionHost(WebApplication app)
    {
        _app = app;
    }

    /// <summary>
    /// Builds a host with the orders map. By default <c>admin</c> reads and writes orders and <c>reader</c> reads them.
    /// </summary>
    /// <param name="configuration">The application configuration as JSON.</param>
    /// <returns>The host, not started.</returns>
    public static RolePermissionHost WithOrders(string configuration = "{}")
    {
        var builder = CreateBuilder(configuration);
        builder.Services.AddApiSecurity(
                builder.Configuration,
                builder.Environment,
                Audience,
                builder.Services.AddRolePermissions(builder.Configuration, OrdersSection, OrdersDefaults))
            .AddPermissionPolicies(["orders.read", "orders.write"]);
        return Build(builder, ["orders.read", "orders.write"]);
    }

    /// <summary>
    /// Builds a host with the orders map and a catalog map, each on its own bearer scheme. By default only <c>admin</c> writes the catalog.
    /// </summary>
    /// <param name="configuration">The application configuration as JSON.</param>
    /// <returns>The host, not started.</returns>
    public static RolePermissionHost WithOrdersAndCatalog(string configuration)
    {
        var builder = CreateBuilder(configuration);
        var orders = builder.Services.AddRolePermissions(builder.Configuration, OrdersSection, OrdersDefaults);
        var catalog = builder.Services.AddRolePermissions(builder.Configuration, CatalogSection, CatalogDefaults);
        builder.Services.AddApiSecurity(
                builder.Configuration,
                builder.Environment,
                [new ApiBearerScheme(OrdersScheme, "orders-api", orders), new ApiBearerScheme(CatalogScheme, "catalog-api", catalog)])
            .AddPermissionPolicies(["orders.read", "orders.write"], OrdersScheme)
            .AddPermissionPolicies(["catalog.write"], CatalogScheme);
        return Build(builder, ["orders.read", "orders.write", "catalog.write"]);
    }

    /// <summary>Starts the host, which validates its maps.</summary>
    public async Task Start() => await _app.StartAsync(TestContext.Current.CancellationToken);

    /// <summary>Requests the endpoint of a permission with a token that carries one role.</summary>
    /// <param name="role">The role in the token.</param>
    /// <param name="permission">The permission that the endpoint requires.</param>
    /// <returns>The status of the response.</returns>
    public async Task<HttpStatusCode> Request(string role, string permission)
    {
        using var client = _app.GetTestClient();
        ApiTestAuthentication.ConfigureAuthenticatedClient(client, Audience, role);
        using var response = await client.GetAsync(new Uri($"/{permission}", UriKind.Relative), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();

    private static WebApplicationBuilder CreateBuilder(string configuration)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(new TestOutputLoggerProvider());
        builder.Configuration
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(configuration)))
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ApiAuthenticationDefaults.AuthorityConfigurationKey] = ApiTestAuthentication.Authority,
                [ApiAuthenticationDefaults.IssuerConfigurationKey] = ApiTestAuthentication.Authority
            });
        return builder;
    }

    private static RolePermissionHost Build(WebApplicationBuilder builder, IReadOnlyCollection<string> permissions)
    {
        // WHY: this replaces the audience of every scheme, so the policy's scheme alone decides which map applies to a token.
        ApiTestAuthentication.ConfigureJwtBearer(builder.Services, Audience);
        var app = builder.Build();
        app.UseApiSecurity();
        foreach (var permission in permissions)
        {
            app.MapGet($"/{permission}", static () => "ok").RequireAuthorization(permission);
        }

        return new RolePermissionHost(app);
    }
}
