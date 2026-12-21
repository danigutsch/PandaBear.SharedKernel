using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Stands in for an application's authentication event handlers and records each event that reaches them.</summary>
internal sealed class AuthenticationEventRecorder
{
    /// <summary>The events that reached the application's handlers, with their contexts, in arrival order.</summary>
    public List<(string Event, object Context)> Received { get; } = [];

    /// <summary>A signed-in "alice".</summary>
    /// <returns>The principal.</returns>
    public static ClaimsPrincipal Alice() => new(new ClaimsIdentity([new Claim("sub", "alice")], "oidc"));

    /// <summary>Subscribes to every OpenID Connect event except the validated token, which token management acts on.</summary>
    /// <param name="options">The application's OpenID Connect options.</param>
    public void Subscribe(OpenIdConnectOptions options)
    {
        var events = options.Events;
        events.OnAccessDenied = async context => await Record(nameof(OpenIdConnectEvents.AccessDenied), context);
        events.OnRemoteFailure = async context => await Record(nameof(OpenIdConnectEvents.RemoteFailure), context);
        events.OnTicketReceived = async context => await Record(nameof(OpenIdConnectEvents.TicketReceived), context);
        events.OnAuthenticationFailed = async context => await Record(nameof(OpenIdConnectEvents.AuthenticationFailed), context);
        events.OnAuthorizationCodeReceived = async context => await Record(nameof(OpenIdConnectEvents.AuthorizationCodeReceived), context);
        events.OnMessageReceived = async context => await Record(nameof(OpenIdConnectEvents.MessageReceived), context);
        events.OnRedirectToIdentityProvider = async context => await Record(nameof(OpenIdConnectEvents.RedirectToIdentityProvider), context);
        events.OnRedirectToIdentityProviderForSignOut = async context => await Record(nameof(OpenIdConnectEvents.RedirectToIdentityProviderForSignOut), context);
        events.OnSignedOutCallbackRedirect = async context => await Record(nameof(OpenIdConnectEvents.SignedOutCallbackRedirect), context);
        events.OnRemoteSignOut = async context => await Record(nameof(OpenIdConnectEvents.RemoteSignOut), context);
        events.OnTokenResponseReceived = async context => await Record(nameof(OpenIdConnectEvents.TokenResponseReceived), context);
        events.OnUserInformationReceived = async context => await Record(nameof(OpenIdConnectEvents.UserInformationReceived), context);
        events.OnPushAuthorization = async context => await Record(nameof(OpenIdConnectEvents.PushAuthorization), context);
    }

    /// <summary>Subscribes to the cookie events that token management only forwards.</summary>
    /// <param name="options">The application's cookie options.</param>
    public void Subscribe(CookieAuthenticationOptions options)
    {
        var events = options.Events;
        events.OnCheckSlidingExpiration = async context => await Record(nameof(CookieAuthenticationEvents.CheckSlidingExpiration), context);
        events.OnSigningIn = async context => await Record(nameof(CookieAuthenticationEvents.SigningIn), context);
        events.OnSignedIn = async context => await Record(nameof(CookieAuthenticationEvents.SignedIn), context);
        events.OnRedirectToLogout = async context => await Record(nameof(CookieAuthenticationEvents.RedirectToLogout), context);
        events.OnRedirectToLogin = async context => await Record(nameof(CookieAuthenticationEvents.RedirectToLogin), context);
        events.OnRedirectToReturnUrl = async context => await Record(nameof(CookieAuthenticationEvents.RedirectToReturnUrl), context);
        events.OnRedirectToAccessDenied = async context => await Record(nameof(CookieAuthenticationEvents.RedirectToAccessDenied), context);
    }

    private Task Record(string name, object context)
    {
        Received.Add((name, context));
        return Task.CompletedTask;
    }
}
