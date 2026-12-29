using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which documents of public keys are read, and that a refusal quotes nothing of them.</summary>
[Trait(TestTraitNames.CapabilityName, "AuthorizedKeys")]
public sealed class InboundKeysTests
{
    private const string NoObject = "The document is not a JSON object with distinct member names.";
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
    [InlineData("""["KEY1", "KEY2"]""", true)]
    [InlineData("""["KEY2 other comment", "KEY1 a", "KEY1 b"]""", true)]
    [InlineData("""["KEY1"]""", false)]
    [InlineData("\"KEY1 a\"", false)]
    [InlineData("""["KEY1", "KEY2", "KEY3"]""", false)]
    [InlineData("""["KEY1", "KEY3"]""", false)]
    [InlineData("""["KEY1", "KEY2", "RSA"]""", false)]
    [InlineData("[]", false)]
    public void Keys_are_compared_as_sets_of_type_and_key(string value, bool expected)
    {
        // Arrange
        var keys = OfferedKeys.Declared(1, 2);

        // Act
        var isSame = keys.HasSameKeys(OfferedKeys.Member(value), "example.keys");

        // Assert
        isSame.ShouldBe(expected);
    }

    [Fact]
    public void One_text_with_the_only_declared_key_is_the_same()
    {
        // Arrange
        var keys = OfferedKeys.Declared(1);

        // Act
        var isSame = keys.HasSameKeys(OfferedKeys.Member("\"KEY1 user@example\""), "example.keys");

        // Assert
        isSame.ShouldBeTrue();
    }

    [Theory]
    [InlineData("""["KEY1", "from=\"192.0.2.1\" KEY2"]""", "The member example.keys[1] must be a public key on one line without login options.")]
    [InlineData("""["command=\"synthetic-secret\" KEY1", "KEY2"]""", "The member example.keys[0] must be a public key on one line without login options.")]
    [InlineData("\"restrict KEY1\"", "The member example.keys must be a public key on one line without login options.")]
    [InlineData("\"KEY1\\nKEY2\"", "The member example.keys must be a public key on one line without login options.")]
    [InlineData("\"ssh-ed25519 synthetic-secret\"", "The member example.keys must be a public key on one line without login options.")]
    [InlineData("\"ssh-rsa synthetic-secret\"", "The member example.keys must be a public key on one line without login options.")]
    [InlineData("\"\"", "The member example.keys must be a public key on one line without login options.")]
    [InlineData("[1]", "The member example.keys[0] must be a public key on one line without login options.")]
    [InlineData("[null]", "The member example.keys[0] must be a public key on one line without login options.")]
    [InlineData("""{ "synthetic-secret": 1 }""", "The member example.keys must be a text with one public key or a list of such texts.")]
    [InlineData("null", "The member example.keys must be a text with one public key or a list of such texts.")]
    [InlineData("1, \"example.keys\": 2", NoObject)]
    [InlineData("""{ "a": "synthetic-secret", "a": 2 }""", NoObject)]
    [InlineData("\"synthetic-secret", NoObject)]
    [InlineData("""{ "\ud800": 1, "\ud800": 2 }""", NoObject)]
    public void Keys_that_cannot_be_compared_are_refused_without_a_quote(string value, string message)
    {
        // Arrange
        var keys = OfferedKeys.Declared(1, 2);
        Action compare = () => keys.HasSameKeys(OfferedKeys.Member(value), "example.keys");

        // Act
        var exception = compare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"example.keys\"")]
    public void Compared_keys_must_be_in_an_object(string json)
    {
        // Arrange
        var keys = OfferedKeys.Declared(1);
        Action compare = () => keys.HasSameKeys(Encoding.UTF8.GetBytes(json), "example.keys");

        // Act
        var exception = compare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(NoObject);
    }

    [Theory]
    [InlineData("""{ "example": { "keys": "KEY1" } }""")]
    [InlineData("""{ "other": { "example.keys": "KEY1" } }""")]
    public void The_compared_member_is_a_top_level_name_and_no_path(string json)
    {
        // Arrange
        var keys = OfferedKeys.Declared(1);
        Action compare = () => keys.HasSameKeys(Encoding.UTF8.GetBytes(OfferedKeys.Filled(json)), "example.keys");

        // Act
        var exception = compare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The document has no member example.keys.");
    }

    [Fact]
    public void Declared_keys_that_are_not_valid_are_not_compared()
    {
        // Arrange
        InboundKeys keys = new() { Device = "desk", AuthorizedKeys = ["restrict " + Entry] };
        Action compare = () => keys.HasSameKeys(OfferedKeys.Member("[]"), "example.keys");

        // Act
        var exception = compare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("authorizedKeys[0] must be a distinct ed25519 public key without login options.");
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
