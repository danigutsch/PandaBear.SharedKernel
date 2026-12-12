namespace SharedKernel.Encodings.Tests.Unit;

/// <summary>Exercises the OpenSSH wire-key validation shared by installer and secrets tooling.</summary>
public sealed class SshKeyBlobTests
{
    [Theory]
    [InlineData("ssh-ed25519", "AAAAC3NzaC1lZDI1NTE5AAAAIAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g", true)]
    [InlineData("ssh-rsa", "AAAAB3NzaC1yc2EAAAADAQABAAAABACAAAE=", true)]
    [InlineData("ssh-other", "AAAAB3NzaC1yc2EAAAADAQABAAAABACAAAE=", false)]
    [InlineData("ssh-ed25519", "AAAAB3NzaC1yc2EAAAADAQABAAAABACAAAE=", false)]
    [InlineData("ssh-rsa", "AAAAB3NzaC1yc2EAAAADAQABAAAABACAAAEA", false)]
    [InlineData("ssh-ed25519", "AA==", false)]
    public void Checks_the_algorithm_and_complete_binary_record(string algorithm, string encoded, bool expected)
    {
        // Act
        var valid = SshKeyBlob.IsExactly(algorithm, Convert.FromBase64String(encoded));

        // Assert
        valid.ShouldBe(expected);
    }
}
