using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.VaultwardenSites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the exact documents that the tool sends for a new item and for a merge into a live one: property names, nulls, encryption and what is preserved.</summary>
public sealed class VaultwardenWriterTests
{
    [Fact]
    public void A_new_login_has_exactly_the_documented_properties()
    {
        // Arrange
        using var key = Key();
        var item = new VaultwardenItem("name", VaultwardenItemKind.Login, "f#k", "svc", "https://a.example.test", "a note", null, false);

        // Act
        var document = VaultwardenCipherWriter.Create(item, "pw", "org-1", "user-1", key);

        // Assert
        JsonNode.DeepEquals(Plain(document, key), JsonNode.Parse("""
            {"type":1,"organizationId":"org-1","encryptedFor":"user-1","folderId":null,"favorite":false,"reprompt":0,"name":"«name»","notes":"«a note»",
             "login":{"username":"«svc»","password":"«pw»","totp":null,"uris":[{"uri":"«https://a.example.test»","match":1}]},"fields":[]}
            """)).ShouldBeTrue(Plain(document, key)!.ToJsonString());
    }

    [Fact]
    public void A_new_login_without_optional_values_sends_nulls_and_no_address()
    {
        // Arrange
        using var key = Key();

        // Act
        var document = VaultwardenCipherWriter.Create(new VaultwardenItem("name", VaultwardenItemKind.Login, "f#k", null, null, null, null, false), "pw", "org-1", "user-1", key);

        // Assert
        JsonNode.DeepEquals(Plain(document, key), JsonNode.Parse("""
            {"type":1,"organizationId":"org-1","encryptedFor":"user-1","folderId":null,"favorite":false,"reprompt":0,"name":"«name»","notes":null,
             "login":{"username":null,"password":"«pw»","totp":null,"uris":[]},"fields":[]}
            """)).ShouldBeTrue(Plain(document, key)!.ToJsonString());
    }

    [Fact]
    public void A_new_note_keeps_its_value_in_one_hidden_field()
    {
        // Arrange
        using var key = Key();

        // Act
        var document = VaultwardenCipherWriter.Create(new VaultwardenItem("name", VaultwardenItemKind.Note, "f#k", null, null, "n", "tok", false), "pw", "org-1", "user-1", key);

        // Assert
        JsonNode.DeepEquals(Plain(document, key), JsonNode.Parse("""
            {"type":2,"organizationId":"org-1","encryptedFor":"user-1","folderId":null,"favorite":false,"reprompt":0,"name":"«name»","notes":"«n»",
             "secureNote":{"type":0},"fields":[{"name":"«tok»","value":"«pw»","type":1}]}
            """)).ShouldBeTrue(Plain(document, key)!.ToJsonString());
    }

    [Fact]
    public void Every_encrypted_value_of_a_document_differs_from_its_text_and_uses_a_fresh_iv()
    {
        // Arrange
        using var key = Key();
        // WHY: A space never occurs in "2.<base64>|<base64>|<base64>", so the password can only appear if it was not encrypted.
        const string password = "pass word";
        var item = new VaultwardenItem("name", VaultwardenItemKind.Login, "f#k", "svc", "https://a", "n", null, false);
        var first = VaultwardenCipherWriter.Create(item, password, "o", "u", key);

        // Act
        var second = VaultwardenCipherWriter.Create(item, password, "o", "u", key);

        // Assert
        first["name"]!.GetValue<string>().ShouldStartWith("2.", StringComparison.Ordinal);
        first["name"]!.GetValue<string>().ShouldNotBe(second["name"]!.GetValue<string>());
        first["login"]!["password"]!.GetValue<string>().ShouldNotContain(password, StringComparison.Ordinal);
    }

    [Fact]
    public void Merging_a_login_rewrites_what_is_declared_and_keeps_everything_else()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""
            {"id":"x","type":1,"favorite":true,"folderId":"folder","name":"{{{Encrypted("old", key)}}}","notes":"{{{Encrypted("old note", key)}}}","encryptedFor":"someone",
             "login":{"username":"{{{Encrypted("old", key)}}}","password":"{{{Encrypted("old", key)}}}","totp":"{{{Encrypted("seed", key)}}}","uris":[{"uri":"{{{Encrypted("https://person", key)}}}","match":null}]},
             "fields":[{"name":"{{{Encrypted("keep", key)}}}","value":"{{{Encrypted("me", key)}}}","type":0}]}
            """)!;
        var live = Cipher("n", 1, key, username: "old", password: "old", uris: ["https://person"], raw: raw);

        // Act
        var merged = VaultwardenCipherWriter.Merge(live, new VaultwardenItem("n", VaultwardenItemKind.Login, "f#k", "svc", "https://new", "fresh", null, false), "pw", "user-1");

        // Assert
        JsonNode.DeepEquals(Plain(merged, key), JsonNode.Parse("""
            {"id":"x","type":1,"favorite":true,"folderId":"folder","name":"«n»","notes":"«fresh»","encryptedFor":"user-1",
             "login":{"username":"«svc»","password":"«pw»","totp":"«seed»","uris":[{"uri":"«https://person»","match":null},{"uri":"«https://new»","match":1}]},
             "fields":[{"name":"«keep»","value":"«me»","type":0}]}
            """)).ShouldBeTrue(Plain(merged, key)!.ToJsonString());
        JsonNode.DeepEquals(live.Raw, raw).ShouldBeTrue();
        merged.ShouldNotBeSameAs(raw);
    }

    [Fact]
    public void Merging_a_login_leaves_undeclared_values_an_existing_address_and_a_seeded_password_alone()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""
            {"type":1,"name":"{{{Encrypted("n", key)}}}","notes":"{{{Encrypted("keep note", key)}}}",
             "login":{"username":"{{{Encrypted("keep user", key)}}}","password":"{{{Encrypted("keep pw", key)}}}","uris":[{"uri":"{{{Encrypted("https://same", key)}}}","match":null}]}}
            """)!;
        var live = Cipher("n", 1, key, username: "keep user", password: "keep pw", uris: ["https://same"], notes: "keep note", raw: raw);

        // Act
        var merged = VaultwardenCipherWriter.Merge(live, new VaultwardenItem("n", VaultwardenItemKind.Login, "f#k", null, "https://same", null, null, true), "ignored", "user-1");

        // Assert
        JsonNode.DeepEquals(Plain(merged, key), JsonNode.Parse("""
            {"type":1,"name":"«n»","notes":"«keep note»","encryptedFor":"user-1",
             "login":{"username":"«keep user»","password":"«keep pw»","uris":[{"uri":"«https://same»","match":null}]}}
            """)).ShouldBeTrue(Plain(merged, key)!.ToJsonString());
    }

    [Fact]
    public void Merging_a_login_without_a_login_object_creates_one()
    {
        // Arrange
        using var key = Key();
        var live = Cipher("n", 1, key, raw: (JsonObject)JsonNode.Parse("""{"type":1}""")!);

        // Act
        var merged = VaultwardenCipherWriter.Merge(live, new VaultwardenItem("n", VaultwardenItemKind.Login, "f#k", null, "https://new", null, null, false), "pw", "u");

        // Assert
        JsonNode.DeepEquals(Plain(merged, key), JsonNode.Parse("""{"type":1,"encryptedFor":"u","name":"«n»","login":{"password":"«pw»","uris":[{"uri":"«https://new»","match":1}]}}""")).ShouldBeTrue();
    }

    [Fact]
    public void Merging_a_note_replaces_only_its_own_field_and_keeps_the_secure_note_properties()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""
            {"type":2,"name":"{{{Encrypted("n", key)}}}","secureNote":{"type":0,"extra":1},
             "fields":[{"name":"{{{Encrypted("other", key)}}}","value":"{{{Encrypted("o", key)}}}","type":0},{"name":"{{{Encrypted("tok", key)}}}","value":"{{{Encrypted("old", key)}}}","type":1}]}
            """)!;
        var live = Cipher("n", 2, key, fields: [("other", "o", 0), ("tok", "old", 1)], raw: raw);

        // Act
        var merged = VaultwardenCipherWriter.Merge(live, new VaultwardenItem("n", VaultwardenItemKind.Note, "f#k", null, null, null, "tok", false), "new", "u");

        // Assert
        JsonNode.DeepEquals(Plain(merged, key), JsonNode.Parse("""
            {"type":2,"name":"«n»","encryptedFor":"u","secureNote":{"type":0,"extra":1},
             "fields":[{"name":"«other»","value":"«o»","type":0},{"name":"«tok»","value":"«new»","type":1}]}
            """)).ShouldBeTrue(Plain(merged, key)!.ToJsonString());
    }

    [Fact]
    public void Merging_a_seed_only_note_keeps_an_existing_field_and_adds_a_missing_one()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""{"type":2,"fields":[{"name":"{{{Encrypted("tok", key)}}}","value":"{{{Encrypted("old", key)}}}","type":1}]}""")!;
        var item = new VaultwardenItem("n", VaultwardenItemKind.Note, "f#k", null, null, null, "tok", true);

        // Act
        var kept = VaultwardenCipherWriter.Merge(Cipher("n", 2, key, fields: [("tok", "old", 1)], raw: raw), item, "new", "u");

        // Assert
        JsonNode.DeepEquals(Plain(kept, key), JsonNode.Parse("""{"type":2,"encryptedFor":"u","name":"«n»","secureNote":{"type":0},"fields":[{"name":"«tok»","value":"«old»","type":1}]}""")).ShouldBeTrue(Plain(kept, key)!.ToJsonString());
        var added = VaultwardenCipherWriter.Merge(Cipher("n", 2, key, fields: [], raw: (JsonObject)JsonNode.Parse("""{"type":2}""")!), item, "new", "u");
        JsonNode.DeepEquals(Plain(added, key), JsonNode.Parse("""{"type":2,"encryptedFor":"u","name":"«n»","secureNote":{"type":0},"fields":[{"name":"«tok»","value":"«new»","type":1}]}""")).ShouldBeTrue(Plain(added, key)!.ToJsonString());
    }

    [Fact]
    public void A_field_that_the_reader_did_not_list_is_kept_even_beyond_the_listed_ones()
    {
        // Arrange
        using var key = Key();
        var raw = (JsonObject)JsonNode.Parse($$$"""{"type":2,"fields":[{"name":"{{{Encrypted("tok", key)}}}","value":"{{{Encrypted("old", key)}}}","type":1},{"name":"{{{Encrypted("extra", key)}}}","value":"{{{Encrypted("e", key)}}}","type":0}]}""")!;

        // Act
        var merged = VaultwardenCipherWriter.Merge(Cipher("n", 2, key, fields: [("tok", "old", 1)], raw: raw), new VaultwardenItem("n", VaultwardenItemKind.Note, "f#k", null, null, null, "tok", false), "new", "u");

        // Assert
        JsonNode.DeepEquals(Plain(merged, key)!["fields"], JsonNode.Parse("""[{"name":"«extra»","value":"«e»","type":0},{"name":"«tok»","value":"«new»","type":1}]""")).ShouldBeTrue(Plain(merged, key)!["fields"]!.ToJsonString());
    }

    [Fact]
    public void The_type_numbers_are_one_for_a_login_and_two_for_a_note()
    {
        // Act, Assert
        VaultwardenCipherWriter.TypeOf(VaultwardenItemKind.Login).ShouldBe(1);
        VaultwardenCipherWriter.TypeOf(VaultwardenItemKind.Note).ShouldBe(2);
    }
}
