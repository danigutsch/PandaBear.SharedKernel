using Microsoft.AspNetCore.RateLimiting;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the declaration that puts a rate-limit policy under the startup check of the client address trust.</summary>
public sealed class RemoteAddressPolicyDeclarationTests
{
    [Fact]
    public void A_declared_policy_is_recorded_for_its_options_only()
    {
        // Arrange
        var options = new RateLimiterOptions();
        var otherOptions = new RateLimiterOptions();

        // Act
        var returned = options.DeclareRemoteAddressPolicy("first").DeclareRemoteAddressPolicy("second");

        // Assert
        returned.ShouldBeSameAs(options);
        RemoteAddressPolicies.Of(options).ShouldBe(["first", "second"]);
        RemoteAddressPolicies.Of(otherOptions).ShouldBeEmpty();
    }

    [Fact]
    public void Declaring_a_policy_needs_options_and_a_name()
    {
        // Arrange
        var options = new RateLimiterOptions();
        Action withoutOptions = () => RemoteAddressPolicyRateLimiterOptionsExtensions.DeclareRemoteAddressPolicy(null!, "policy");
        Action withoutName = () => options.DeclareRemoteAddressPolicy(" ");

        // Act, Assert
        withoutOptions.ShouldThrow<ArgumentNullException>();
        withoutName.ShouldThrow<ArgumentException>();
    }
}
