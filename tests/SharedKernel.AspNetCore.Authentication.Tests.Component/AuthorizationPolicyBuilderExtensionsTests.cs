using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>
/// Verifies application-owned permission policy requirements.
/// </summary>
public sealed class AuthorizationPolicyBuilderExtensionsTests
{
    [Fact]
    public void Requires_the_application_permission_claim()
    {
        // Arrange
        var builder = new AuthorizationPolicyBuilder();

        // Act
        var result = builder.RequirePermission("tours.read");
        var policy = result.Build();

        // Assert
        policy.Requirements.ShouldHaveSingleItem();
        policy.Requirements.OfType<ClaimsAuthorizationRequirement>().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Rejects_blank_permissions(string permission)
    {
        // Arrange
        var builder = new AuthorizationPolicyBuilder();

        // Act
        Action action = () => builder.RequirePermission(permission);

        // Assert
        action.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void AddPermissionPolicies_registers_one_policy_per_permission_named_like_it()
    {
        // Act
        var options = PermissionPolicyTestOptions.Configure(builder => builder.AddPermissionPolicies(["tours.read", "tours.write"]));

        // Assert
        foreach (var permission in new[] { "tours.read", "tours.write" })
        {
            var policy = options.GetPolicy(permission).ShouldNotBeNull();
            policy.AuthenticationSchemes.ShouldBeEmpty();
            var requirement = policy.Requirements.OfType<ClaimsAuthorizationRequirement>().ShouldHaveSingleItem();
            requirement.ClaimType.ShouldBe(ApiAuthenticationDefaults.PermissionClaimType);
            requirement.AllowedValues.ShouldBe([permission]);
        }
    }

    [Fact]
    public void AddPermissionPolicies_returns_the_builder_for_chaining()
    {
        // Arrange
        var services = new ServiceCollection();
        var builder = services.AddAuthorizationBuilder();

        // Act
        var result = builder.AddPermissionPolicies(["a.read"]);

        // Assert
        result.ShouldBeSameAs(builder);
    }

    [Fact]
    public void AddPermissionPolicies_authenticates_every_policy_with_the_scheme()
    {
        // Act
        var options = PermissionPolicyTestOptions.Configure(builder => builder.AddPermissionPolicies(["a.read", "a.write"], "Catalog"));

        // Assert
        options.GetPolicy("a.read").ShouldNotBeNull().AuthenticationSchemes.ShouldBe(["Catalog"]);
        options.GetPolicy("a.write").ShouldNotBeNull().AuthenticationSchemes.ShouldBe(["Catalog"]);
    }

    [Fact]
    public void AddPermissionPolicies_keeps_the_policies_the_host_registered()
    {
        // Act
        var options = PermissionPolicyTestOptions.Configure(builder => builder
            .AddPolicy("custom", policy => policy.RequireAuthenticatedUser())
            .AddPermissionPolicies(["a.read"]));

        // Assert
        options.GetPolicy("custom").ShouldNotBeNull();
        options.GetPolicy("a.read").ShouldNotBeNull();
    }

    [Fact]
    public void AddPermissionPolicies_refuses_a_repeated_permission_before_registering_any()
    {
        // Arrange
        var services = new ServiceCollection();
        var builder = services.AddAuthorizationBuilder();

        // Act
        Action action = () => builder.AddPermissionPolicies(["a.read", "b.read", "a.read"]);

        // Assert
        action.ShouldThrow<ArgumentException>();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        options.GetPolicy("a.read").ShouldBeNull();
        options.GetPolicy("b.read").ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AddPermissionPolicies_refuses_a_blank_permission_or_scheme(string blank)
    {
        // Arrange
        var builder = new ServiceCollection().AddAuthorizationBuilder();

        // Act
        Action blankPermission = () => builder.AddPermissionPolicies(["a.read", blank]);
        Action blankScheme = () => builder.AddPermissionPolicies(["a.read"], blank);

        // Assert
        blankPermission.ShouldThrow<ArgumentException>();
        blankScheme.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void AddPermissionPolicies_refuses_missing_arguments()
    {
        // Arrange
        var builder = new ServiceCollection().AddAuthorizationBuilder();

        // Act
        Action noBuilder = () => AuthorizationPolicyBuilderExtensions.AddPermissionPolicies(null!, ["a"]);
        Action noPermissions = () => builder.AddPermissionPolicies(null!);

        // Assert
        noBuilder.ShouldThrow<ArgumentNullException>();
        noPermissions.ShouldThrow<ArgumentNullException>();
    }
}
