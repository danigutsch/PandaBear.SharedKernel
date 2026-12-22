using Microsoft.IdentityModel.Tokens;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Names the expectations the bearer tests state about a token validation result.</summary>
internal static class TokenValidationShouldExtensions
{
    /// <summary>Asserts that validation rejected the token because its audience is not exactly the required one.</summary>
    /// <param name="result">The validation result.</param>
    public static void ShouldBeRejectedForAudience(this TokenValidationResult result)
    {
        result.IsValid.ShouldBeFalse();
        result.Exception.ShouldBeOfType<SecurityTokenInvalidAudienceException>();
    }
}
