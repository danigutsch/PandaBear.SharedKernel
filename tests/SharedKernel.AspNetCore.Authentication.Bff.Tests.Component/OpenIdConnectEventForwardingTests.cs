using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Tests that token management leaves every other OpenID Connect event with the application's own handler.</summary>
public sealed class OpenIdConnectEventForwardingTests : IDisposable
{
    private static readonly AuthenticationScheme Scheme = new(OpenIdConnectDefaults.AuthenticationScheme, null, typeof(OpenIdConnectHandler));

    private readonly AuthenticationEventRecorder _application = new();
    private readonly BffTestHost _host;
    private readonly OpenIdConnectOptions _options;
    private readonly DefaultHttpContext _request;

    /// <summary>Creates a host whose application subscribes to every OpenID Connect event.</summary>
    public OpenIdConnectEventForwardingTests()
    {
        _host = new BffTestHost(services: services => services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, _application.Subscribe));
        _options = _host.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        _request = new DefaultHttpContext { RequestServices = _host.CreateRequestServices() };
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task An_access_denied_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new AccessDeniedContext(_request, Scheme, _options);

        // Act
        await _options.Events.AccessDenied(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.AccessDenied), context));
    }

    [Fact]
    public async Task A_remote_failure_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new RemoteFailureContext(_request, Scheme, _options, new InvalidOperationException("The provider refused."));

        // Act
        await _options.Events.RemoteFailure(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.RemoteFailure), context));
    }

    [Fact]
    public async Task A_ticket_received_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new TicketReceivedContext(_request, Scheme, _options, new AuthenticationTicket(AuthenticationEventRecorder.Alice(), Scheme.Name));

        // Act
        await _options.Events.TicketReceived(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.TicketReceived), context));
    }

    [Fact]
    public async Task An_authentication_failed_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new AuthenticationFailedContext(_request, Scheme, _options);

        // Act
        await _options.Events.AuthenticationFailed(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.AuthenticationFailed), context));
    }

    [Fact]
    public async Task An_authorization_code_received_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new AuthorizationCodeReceivedContext(_request, Scheme, _options, new AuthenticationProperties());

        // Act
        await _options.Events.AuthorizationCodeReceived(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.AuthorizationCodeReceived), context));
    }

    [Fact]
    public async Task A_message_received_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new MessageReceivedContext(_request, Scheme, _options, new AuthenticationProperties());

        // Act
        await _options.Events.MessageReceived(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.MessageReceived), context));
    }

    [Fact]
    public async Task A_redirect_to_the_identity_provider_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext(_request, Scheme, _options, new AuthenticationProperties());

        // Act
        await _options.Events.RedirectToIdentityProvider(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.RedirectToIdentityProvider), context));
    }

    [Fact]
    public async Task A_redirect_to_the_identity_provider_for_sign_out_reaches_the_application_handler()
    {
        // Arrange
        var context = new RedirectContext(_request, Scheme, _options, new AuthenticationProperties());

        // Act
        await _options.Events.RedirectToIdentityProviderForSignOut(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.RedirectToIdentityProviderForSignOut), context));
    }

    [Fact]
    public async Task A_signed_out_callback_redirect_reaches_the_application_handler()
    {
        // Arrange
        var context = new RemoteSignOutContext(_request, Scheme, _options, new OpenIdConnectMessage());

        // Act
        await _options.Events.SignedOutCallbackRedirect(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.SignedOutCallbackRedirect), context));
    }

    [Fact]
    public async Task A_remote_sign_out_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new RemoteSignOutContext(_request, Scheme, _options, new OpenIdConnectMessage());

        // Act
        await _options.Events.RemoteSignOut(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.RemoteSignOut), context));
    }

    [Fact]
    public async Task A_token_response_received_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new TokenResponseReceivedContext(_request, Scheme, _options, AuthenticationEventRecorder.Alice(), new AuthenticationProperties());

        // Act
        await _options.Events.TokenResponseReceived(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.TokenResponseReceived), context));
    }

    [Fact]
    public async Task A_user_information_received_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new UserInformationReceivedContext(_request, Scheme, _options, AuthenticationEventRecorder.Alice(), new AuthenticationProperties());

        // Act
        await _options.Events.UserInformationReceived(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.UserInformationReceived), context));
    }

    [Fact]
    public async Task A_push_authorization_event_reaches_the_application_handler()
    {
        // Arrange
        var context = new PushedAuthorizationContext(_request, Scheme, _options, new OpenIdConnectMessage(), new AuthenticationProperties());

        // Act
        await _options.Events.PushAuthorization(context);

        // Assert
        _application.Received.ShouldHaveSingleItem().ShouldBe((nameof(OpenIdConnectEvents.PushAuthorization), context));
    }
}
