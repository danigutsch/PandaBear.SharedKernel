using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Starts a web application with real JWT bearer authentication and authentication-event telemetry.</summary>
internal static class SecurityEventTestApp
{
    // Generated per process so no key material is stored in source.
    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    /// <summary>Creates a validly signed token that carries no claim, so it authenticates but fails the <c>admin</c> policy.</summary>
    /// <returns>The compact token.</returns>
    public static string CreateValidToken() => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = "test-issuer",
        Audience = "test-audience",
        Subject = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", "user-1")]),
        SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
    });

    /// <summary>Starts the application with authentication-event telemetry registered.</summary>
    /// <param name="meters">The meter factory and collector.</param>
    /// <param name="logger">The logger that records reporter output.</param>
    /// <returns>The started application.</returns>
    public static async Task<WebApplication> Start(MeterCollector meters, RecordingLogger<AuthenticationEventReporter> logger)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IMeterFactory>(meters);
        builder.Services.AddSingleton<ILogger<AuthenticationEventReporter>>(logger);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Configuration = new OpenIdConnectConfiguration();
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    IssuerSigningKey = SigningKey,
                    ValidIssuer = "test-issuer",
                    ValidAudience = "test-audience"
                };
            });
        builder.Services.AddAuthorization(options => options.AddPolicy("admin", policy => policy.RequireClaim("role", "admin")));
        builder.Services.AddAuthenticationEventTelemetry();
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/secure", () => "ok").RequireAuthorization();
        app.MapGet("/admin", () => "ok").RequireAuthorization("admin");
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}
