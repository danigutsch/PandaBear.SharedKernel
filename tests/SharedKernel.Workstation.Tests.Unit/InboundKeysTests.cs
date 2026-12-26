using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which documents of public keys are read, and that a refusal quotes nothing of them.</summary>
[Trait(TestTraitNames.CapabilityName, "AuthorizedKeys")]
public sealed class InboundKeysTests
{
    private static readonly string Entry = "ssh-ed25519 " + SshKeys.Ed25519(1);

    [Fact]
    public void A_document_supplies_the_device_and_the_entries()
    {
        // Arrange
        var json = $$"""{ "version": 1, "device": "desk-1", "authorizedKeys": ["{{Entry}} user at example"] }""";

        // Act
        var keys = InboundKeys.ParseDocument(Encoding.UTF8.GetBytes(json));

        // Assert
        keys.Device.ShouldBe("desk-1");
        keys.AuthorizedKeys.ShouldBe([$"{Entry} user at example"]);
    }

    [Theory]
    [InlineData("[]", "authorizedKeys must have 1 to 128 entries.")]
    [InlineData("[\"KEY\", \"KEY synthetic-secret\"]", "authorizedKeys[1] must be a distinct ed25519 public key without login options.")]
    [InlineData("[\"restrict KEY synthetic-secret\"]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[\"KEY\\nsynthetic-secret\"]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[\" KEY\"]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[\"ssh-ed25519 synthetic-secret\"]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[\"ssh-rsa synthetic-secret\"]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[null]", "authorizedKeys[0] must be a distinct ed25519 public key without login options.")]
    [InlineData("[1]", "The document of authorized keys is not valid JSON of its format. See line 1.")]
    public void Entries_that_are_not_plain_distinct_keys_are_refused(string entries, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(entries);
        var json = $$"""{ "version": 1, "device": "desk", "authorizedKeys": {{entries.Replace("KEY", Entry, StringComparison.Ordinal)}} }""";
        Action parse = () => InboundKeys.ParseDocument(Encoding.UTF8.GetBytes(json));

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.b")]
    [InlineData("a b")]
    public void A_device_that_cannot_stand_in_the_marker_is_refused(string device)
    {
        // Arrange
        InboundKeys keys = new() { Device = device, AuthorizedKeys = [Entry] };

        // Act
        var problem = keys.Problem;

        // Assert
        problem.ShouldBe("device must be a name made of letters, digits, _, and -.");
    }
}
