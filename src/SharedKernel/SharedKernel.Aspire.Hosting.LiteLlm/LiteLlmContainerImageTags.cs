namespace Aspire.Hosting;

/// <summary>Pinned container image coordinates for the LiteLLM resource.</summary>
internal static class LiteLlmContainerImageTags
{
    /// <remarks>ghcr.io</remarks>
    public const string Registry = "ghcr.io";

    /// <remarks>berriai/litellm</remarks>
    public const string Image = "berriai/litellm";

    /// <remarks>v1.114.2</remarks>
    public const string Tag = "v1.114.2";

    /// <summary>The digest of the pinned image.</summary>
    public const string Digest = "bbd6a42197374609fba9da8ca2e4a48d96cae2c60662d94ecd4627fe3481bec3";
}
