using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Stands in for an application's authentication event handlers and records each event that reaches them.</summary>
internal sealed class AuthenticationEventRecorder
{
    /// <summary>The events that reached the application's handlers, with their contexts, in arrival order.</summary>
    internal List<(string Event, object Context)> Received { get; } = [];

    /// <summary>A signed-in "alice".</summary>
    /// <returns>The principal.</returns>
    internal static ClaimsPrincipal Alice() => new(new ClaimsIdentity([new Claim("sub", "alice")], "oidc"));

    /// <summary>Subscribes to every OpenID Connect event except the validated token, which token management acts on.</summary>
    /// <param name="options">The application's OpenID Connect options.</param>
    internal void Subscribe(OpenIdConnectOptions options)
    {
        var events = options.Events;
        events.OnAccessDenied = context => Record(nameof(OpenIdConnectEvents.AccessDenied), context);
        events.OnRemoteFailure = context => Record(nameof(OpenIdConnectEvents.RemoteFailure), context);
        events.OnTicketReceived = context => Record(nameof(OpenIdConnectEvents.TicketReceived), context);
        events.OnAuthenticationFailed = context => Record(nameof(OpenIdConnectEvents.AuthenticationFailed), context);
        events.OnAuthorizationCodeReceived = context => Record(nameof(OpenIdConnectEvents.AuthorizationCodeReceived), context);
        events.OnMessageReceived = context => Record(nameof(OpenIdConnectEvents.MessageReceived), context);
        events.OnRedirectToIdentityProvider = context => Record(nameof(OpenIdConnectEvents.RedirectToIdentityProvider), context);
        events.OnRedirectToIdentityProviderForSignOut = context => Record(nameof(OpenIdConnectEvents.RedirectToIdentityProviderForSignOut), context);
        events.OnSignedOutCallbackRedirect = context => Record(nameof(OpenIdConnectEvents.SignedOutCallbackRedirect), context);
        events.OnRemoteSignOut = context => Record(nameof(OpenIdConnectEvents.RemoteSignOut), context);
        events.OnTokenResponseReceived = context => Record(nameof(OpenIdConnectEvents.TokenResponseReceived), context);
        events.OnUserInformationReceived = context => Record(nameof(OpenIdConnectEvents.UserInformationReceived), context);
        events.OnPushAuthorization = context => Record(nameof(OpenIdConnectEvents.PushAuthorization), context);
    }

    /// <summary>Subscribes to the cookie events that token management only forwards.</summary>
    /// <param name="options">The application's cookie options.</param>
    internal void Subscribe(CookieAuthenticationOptions options)
    {
        var events = options.Events;
        events.OnCheckSlidingExpiration = context => Record(nameof(CookieAuthenticationEvents.CheckSlidingExpiration), context);
        events.OnSigningIn = context => Record(nameof(CookieAuthenticationEvents.SigningIn), context);
        events.OnSignedIn = context => Record(nameof(CookieAuthenticationEvents.SignedIn), context);
        events.OnRedirectToLogout = context => Record(nameof(CookieAuthenticationEvents.RedirectToLogout), context);
        events.OnRedirectToLogin = context => Record(nameof(CookieAuthenticationEvents.RedirectToLogin), context);
        events.OnRedirectToReturnUrl = context => Record(nameof(CookieAuthenticationEvents.RedirectToReturnUrl), context);
        events.OnRedirectToAccessDenied = context => Record(nameof(CookieAuthenticationEvents.RedirectToAccessDenied), context);
    }

    private Task Record(string name, object context)
    {
        Received.Add((name, context));
        return Task.CompletedTask;
    }
}
