using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using SharedKernel.AspNetCore.Authentication;

namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Builds in-memory API hosts whose fallback policy admits every authenticated caller and whose permissions have named policies.</summary>
internal static class PermissionApi
{
    /// <summary>The permission that has a policy of the same name.</summary>
    public const string ReadPermission = "orders.read";

    /// <summary>Starts a host with the endpoints that <paramref name="map"/> adds.</summary>
    public static async Task<WebApplication> Started(Action<WebApplication> map)
    {
        var app = NotStarted(map);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    /// <summary>Builds the same host without starting it.</summary>
    public static WebApplication NotStarted(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services
            .AddApiAuthorization(new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal))
            .AddPermissionPolicies([ReadPermission]);
        var app = builder.Build();
        map(app);
        return app;
    }
}
