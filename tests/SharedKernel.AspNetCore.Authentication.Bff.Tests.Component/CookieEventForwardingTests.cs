using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Tests that token management leaves the cookie events it does not act on with the application's own handler.</summary>
public sealed class CookieEventForwardingTests : IDisposable
{
    private static readonly AuthenticationScheme Scheme = new(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));

    private readonly AuthenticationEventRecorder _application = new();
    private readonly BffTestHost _host;
    private readonly CookieAuthenticationOptions _options;
    private readonly DefaultHttpContext _request;

    /// <summary>Creates a host whose application subscribes to the cookie events.</summary>
    public CookieEventForwardingTests()
    {
        _host = new BffTestHost(services: services => services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, _application.Subscribe));
        _options = _host.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);
        _request = new DefaultHttpContext { RequestServices = _host.CreateRequestServices() };
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task A_sliding_expiration_check_reaches_the_application_handler()
    {
        // Arrange
        var ticket = new AuthenticationTicket(AuthenticationEventRecorder.Alice(), Scheme.Name);
        var context = new CookieSlidingExpirationContext(_request, Scheme, _options, ticket, TimeSpan.FromMinutes(40), TimeSpan.FromMinutes(20));

        // Act
        await _options.Events.CheckSlidingExpiration(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.CheckSlidingExpiration), context));
    }

    [Fact]
    public async Task A_signing_in_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new CookieSigningInContext(_request, Scheme, _options, AuthenticationEventRecorder.Alice(), new AuthenticationProperties(), new CookieOptions());

        // Act
        await _options.Events.SigningIn(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.SigningIn), context));
    }

    [Fact]
    public async Task A_signed_in_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new CookieSignedInContext(_request, Scheme, AuthenticationEventRecorder.Alice(), new AuthenticationProperties(), _options);

        // Act
        await _options.Events.SignedIn(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.SignedIn), context));
    }

    [Fact]
    public async Task A_redirect_to_logout_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext<CookieAuthenticationOptions>(_request, Scheme, _options, new AuthenticationProperties(), "/signed-out");

        // Act
        await _options.Events.RedirectToLogout(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.RedirectToLogout), context));
    }

    [Fact]
    public async Task A_redirect_to_login_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext<CookieAuthenticationOptions>(_request, Scheme, _options, new AuthenticationProperties(), "/login");

        // Act
        await _options.Events.RedirectToLogin(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.RedirectToLogin), context));
    }

    [Fact]
    public async Task A_redirect_to_the_return_URL_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext<CookieAuthenticationOptions>(_request, Scheme, _options, new AuthenticationProperties(), "/orders");

        // Act
        await _options.Events.RedirectToReturnUrl(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.RedirectToReturnUrl), context));
    }

    [Fact]
    public async Task A_redirect_to_access_denied_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext<CookieAuthenticationOptions>(_request, Scheme, _options, new AuthenticationProperties(), "/denied");

        // Act
        await _options.Events.RedirectToAccessDenied(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(CookieAuthenticationEvents.RedirectToAccessDenied), context));
    }
}
