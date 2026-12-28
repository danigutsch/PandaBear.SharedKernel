using System.Security.Cryptography;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Publishing;

namespace Aspire.Hosting;

/// <summary>Generates a parameter value from cryptographically random bytes, as standard Base64 text.</summary>
/// <param name="byteCount">The number of random bytes.</param>
internal sealed class Base64RandomBytesParameterDefault(int byteCount) : ParameterDefault
{
    /// <inheritdoc />
    public override string GetDefaultValue() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(byteCount));

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: a manifest can describe only a generated password, not random bytes.</exception>
    public override void WriteToManifest(ManifestPublishingContext context) =>
        throw new NotSupportedException("A manifest cannot describe random bytes as a default. A publish declares the parameter without one.");
}
