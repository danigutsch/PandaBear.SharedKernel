namespace SharedKernel.CI;

/// <summary>The options of one publication of a job image from a committed recipe.</summary>
/// <param name="Root">The root of the checkout, a Git work tree without changes.</param>
/// <param name="Commit">The full commit that is checked out and that supplies the recipe.</param>
/// <param name="Recipe">The recipe directory relative to <paramref name="Root"/>; it holds <c>Containerfile</c> and <c>SHA256SUMS</c>.</param>
/// <param name="Inputs">The absolute directory that holds the files that <c>SHA256SUMS</c> lists.</param>
/// <param name="Image">The image to push as <c>&lt;registry&gt;/&lt;name&gt;:&lt;tag&gt;</c>.</param>
/// <param name="Source">The repository address that the image names as its source, or <see langword="null"/> for no such label.</param>
/// <param name="Rehearsal">The program and arguments that test the built image; <c>{image}</c> in an argument stands for the image ID.</param>
public sealed record ImagePublishRequest(string Root, string Commit, string Recipe, string Inputs, string Image, Uri? Source, IReadOnlyList<string> Rehearsal)
{
    /// <summary>Gets the login for the registry, or <see langword="null"/> to leave the login to what <c>podman</c> already has.</summary>
    public ImageRegistryLogin? Login { get; init; }
}
