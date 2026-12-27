using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>What only Incus needs to run the guest.</summary>
/// <param name="Image">The image, with the name of its server, such as <c>images:debian/13/cloud</c>.</param>
/// <param name="Pool">The name of the storage pool.</param>
/// <param name="Acl">The name of the network ACL.</param>
/// <param name="Fingerprint">The fingerprint that the image must have, or <see langword="null"/>.</param>
internal sealed partial record IncusSettings(string Image, string Pool, string Acl, string? Fingerprint = null)
{
    /// <summary>The name of the provider in the settings.</summary>
    public const string Provider = "incus";

    private const string Name = "must be at most 31 lowercase letters, digits, and hyphens, and start with a letter.";

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (ImageName.IsMatch(Image), "image must name a server and an image, such as images:debian/13/cloud."),
        (GuestForm.IsIdentifier(Pool), "pool " + Name),
        (GuestForm.IsIdentifier(Acl), "acl " + Name),
        (Fingerprint is null || GuestForm.IsDigest(Fingerprint), "fingerprint must be 64 lowercase hexadecimal digits."));

    /// <summary>Gets the image that a new guest is created from. With a fingerprint nothing else than that image can be used.</summary>
    public string PinnedImage => Fingerprint is null ? Image : string.Concat(Image.AsSpan(0, Image.IndexOf(':', StringComparison.Ordinal) + 1), Fingerprint);

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*:[a-z0-9][a-z0-9./-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ImageName { get; }
}
