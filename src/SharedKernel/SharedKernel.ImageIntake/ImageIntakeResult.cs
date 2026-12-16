namespace SharedKernel.ImageIntake;

/// <summary>The typed outcome of an image intake.</summary>
/// <param name="Status">How the intake ended.</param>
/// <param name="Image">The accepted image when <paramref name="Status" /> is <see cref="ImageIntakeStatus.Accepted" />; otherwise <see langword="null" />.</param>
public sealed record ImageIntakeResult(ImageIntakeStatus Status, AcceptedImage? Image = null)
{
    /// <summary>Gets a value that says whether the image was accepted.</summary>
    public bool IsAccepted => Status is ImageIntakeStatus.Accepted;
}
