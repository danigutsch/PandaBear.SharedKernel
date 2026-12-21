using System.Text.Json.Nodes;
using SharedKernel.Cryptography;
using static SharedKernel.Inventory.Tool.Tests.Component.VaultwardenSites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how a live item is read: with the organization key or its own key, with every optional part missing, and refused when anything does not decrypt.</summary>
public sealed class VaultwardenReaderTests
{
    [Fact]
    public void A_complete_login_is_read_with_every_part()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""
            {"id":"i-1","type":1,"collectionIds":["c1","c2"],"name":"{{{Encrypted("n", key)}}}","notes":"{{{Encrypted("note", key)}}}",
             "login":{"username":"{{{Encrypted("svc", key)}}}","password":"{{{Encrypted("pw", key)}}}","uris":[{"uri":"{{{Encrypted("https://a", key)}}}"},{"uri":null},"junk"]},
             "fields":[{"name":"{{{Encrypted("f", key)}}}","value":"{{{Encrypted("v", key)}}}","type":1},{"name":null,"value":null},"junk"]}
            """)!;

        // Act
        var cipher = VaultwardenCipherReader.Read(raw, key)!;

        // Assert
        (cipher.Id, cipher.Type, cipher.Name, cipher.Username, cipher.Password, cipher.Notes).ShouldBe(("i-1", 1, "n", "svc", "pw", "note"));
        cipher.Collections.ShouldBe(["c1", "c2"]);
        cipher.Uris.ShouldBe(["https://a"]);
        cipher.Fields.ShouldBe([("f", "v", 1), (string.Empty, string.Empty, 0)]);
        cipher.Key.ShouldBeSameAs(key);
        cipher.Raw.ShouldBeSameAs(raw);
        cipher.ToString().ShouldBe("Vaultwarden item");
    }

    [Fact]
    public void An_item_with_no_optional_parts_reads_with_empty_lists_and_no_values()
    {
        // Arrange
        using var key = Key();

        // Act
        var cipher = VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse($$$"""{"id":"i","type":2,"name":"{{{Encrypted("n", key)}}}"}""")!, key)!;

        // Assert
        cipher.Collections.ShouldBeEmpty();
        cipher.Uris.ShouldBeEmpty();
        cipher.Fields.ShouldBeEmpty();
        (cipher.Username, cipher.Password, cipher.Notes).ShouldBe((null, null, null));
    }

    [Fact]
    public void An_item_that_has_its_own_key_is_read_with_it_and_the_key_lives_until_the_item_is_wiped()
    {
        // Arrange
        using var organization = Key();
        using var own = new BitwardenKey(Enumerable.Range(100, 64).Select(static i => (byte)i).ToArray());
        var wrapped = BitwardenEncString.Encrypt(own.Bytes, organization);
        var raw = (JsonObject)JsonNode.Parse($$$"""{"id":"i","type":2,"key":"{{{wrapped}}}","name":"{{{Encrypted("n", own)}}}","collectionIds":["c"]}""")!;
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));

        // Act
        var cipher = VaultwardenCipherReader.Read(raw, organization)!;

        // Assert
        cipher.Name.ShouldBe("n");
        cipher.Key.ShouldNotBeSameAs(organization);
        cipher.Key.Bytes.ToArray().ShouldBe(own.Bytes.ToArray());
        wipes.ShouldBe([(64, true)]);
        cipher.Wipe();
        wipes.ShouldBe([(64, true), (64, true)]);
        cipher.Key.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
        organization.Bytes.ToArray().Any(static b => b == 0).ShouldBeFalse();
    }

    [Fact]
    public void An_item_that_cannot_be_read_is_skipped_and_its_own_key_is_overwritten()
    {
        // Arrange
        using var organization = Key();
        using var own = new BitwardenKey(Enumerable.Range(100, 64).Select(static i => (byte)i).ToArray());
        var wrapped = BitwardenEncString.Encrypt(own.Bytes, organization);
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));

        // Act
        var unreadableName = (JsonObject)JsonNode.Parse($$$"""{"id":"i","type":2,"key":"{{{wrapped}}}","name":"2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="}""")!;

        // Assert
        VaultwardenCipherReader.Read(unreadableName, organization).ShouldBeNull();
        wipes.ShouldBe([(64, true), (64, true)]);
        VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse("""{"id":"i","type":2,"key":"2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=","name":"x"}""")!, organization).ShouldBeNull();
        VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse("""{"type":2,"name":"x"}""")!, organization).ShouldBeNull();
        VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse($$$"""{"id":"i","type":2,"name":"{{{Encrypted("n", own)}}}"}""")!, organization).ShouldBeNull();
        VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse($$$"""{"id":"i","type":"two","name":"{{{Encrypted("n", organization)}}}"}""")!, organization).ShouldBeNull();
        VaultwardenCipherReader.Read((JsonObject)JsonNode.Parse($$$"""{"id":"i","type":2,"name":"{{{Encrypted("n", organization)}}}","key":5}""")!, organization)!.Name.ShouldBe("n");
    }
}
