namespace Aspire.Hosting;

/// <summary>Pinned container image coordinates for the Keycloak resource.</summary>
internal static class KeycloakContainerImageTags
{
    /// <remarks>quay.io</remarks>
    internal const string Registry = "quay.io";

    /// <remarks>keycloak/keycloak</remarks>
    internal const string Image = "keycloak/keycloak";

    /// <remarks>26.7.0</remarks>
    internal const string Tag = "26.7.0";

    /// <summary>The digest of the pinned image, without the <c>sha256:</c> prefix.</summary>
    internal const string Digest = "2eb3cd316835c990e69e26ade292ffa78f6fb0db7d5fc6377463c162e1979ac0";
}
