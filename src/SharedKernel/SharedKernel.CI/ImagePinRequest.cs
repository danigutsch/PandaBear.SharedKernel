namespace SharedKernel.CI;

/// <summary>The options of one move of a job image to another tag and digest in the workflow files of a checkout.</summary>
/// <param name="Root">The root of the checkout, a Git work tree.</param>
/// <param name="Image">The image as <c>&lt;registry&gt;/&lt;name&gt;</c>, without tag and digest.</param>
/// <param name="Tag">The tag to write.</param>
/// <param name="Digest">The digest to write, as <c>sha256:</c> and 64 lowercase hexadecimal digits.</param>
/// <param name="Force">Whether to write; <see langword="false"/> only lists what would change.</param>
/// <param name="Workflows">A further workflow directory relative to <paramref name="Root"/>, as the pin check takes it, or <see langword="null"/>.</param>
public sealed record ImagePinRequest(string Root, string Image, string Tag, string Digest, bool Force, string? Workflows = null);
