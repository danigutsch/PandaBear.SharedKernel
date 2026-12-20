namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the store options of the minting commands are read, each wrong combination with its own message.</summary>
public sealed class MintOptionTests
{
    [Theory]
    [InlineData(null, null, null, "Give both the certificate and the private key option, in the same encrypted file.")]
    [InlineData("a.sops.yaml#x", null, null, "Give both the certificate and the private key option, in the same encrypted file.")]
    [InlineData(null, "a.sops.yaml#y", null, "Give both the certificate and the private key option, in the same encrypted file.")]
    [InlineData("a.sops.yaml#x", "a.sops.yaml#x", "x", "The certificate and private key options are")]
    [InlineData("a.sops.yaml#x", "b.sops.yaml#y", "x", "The certificate and private key options are")]
    [InlineData("a.sops.txt#x", "a.sops.txt#y", "x", "The certificate and private key options are")]
    [InlineData("plain.yaml#x", "a.sops.yaml#y", "x", "The certificate and private key options are")]
    [InlineData("a.sops.yaml#x", "plain.yaml#y", "x", "The certificate and private key options are")]
    public void A_wrong_target_has_its_message(string? certificate, string? key, string? kind, string message)
    {
        // Act
        var target = StoreTarget.Read(certificate, key);

        // Assert
        if (kind is null && certificate is null && key is null)
        {
            target.ShouldBeNull();
            return;
        }

        target!.Reference.ShouldBeNull();
        target.Problem.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pair_of_keys_in_one_file_is_a_target()
    {
        // Act
        var target = StoreTarget.Read("a.sops.yaml#x", "a.sops.yaml#y");

        // Assert
        target!.Problem.ShouldBeNull();
        target.Reference!.Value.Certificate.ToString().ShouldBe("a.sops.yaml#x");
        target.Reference.Value.Key.ToString().ShouldBe("a.sops.yaml#y");
    }
}
