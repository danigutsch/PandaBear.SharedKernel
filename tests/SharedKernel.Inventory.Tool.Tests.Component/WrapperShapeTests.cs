namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the roster shapes that the site's remaining wrappers build in code: optional nested sections, an included mapping and one credential per person.</summary>
public sealed class WrapperShapeTests
{
    private const string People = """
        people:
          - username: alice
            display_name: Alice Example
            authentik_groups: [family, admins]
            services:
              homeassistant: true
              forgejo_ssh_keys: [ssh-ed25519 AAAA-alice]
          - username: bob
            display_name: Bob Example
            authentik_groups: [family]
            services:
              homeassistant: false
          - username: carol
            display_name: Carol Example
            authentik_groups: [family]
        """;

    [Fact]
    public async Task Forge_access_takes_the_admins_and_only_the_keys_of_people_who_have_them()
    {
        // Arrange
        using var store = new CustodyStore();
        const string Declaration = """
            access:
              admins:
                each:
                  from: {secret: people.sops.yaml#people}
                  where: {authentik_groups: admins}
                  as: "{username}"
              keys:
                each:
                  from: {secret: people.sops.yaml#people}
                  where:
                    services.forgejo_ssh_keys: {present: true}
                  as:
                    login: "{username}"
                    publicKeys: "{services.forgejo_ssh_keys}"
            """;

        // Act
        var json = await TemplateRun.Expand(store, People, Declaration);

        // Assert
        json.ShouldBe("{\"access\": {\"admins\": [\"alice\"], \"keys\": [{\"login\": \"alice\", \"publicKeys\": [\"ssh-ed25519 AAAA-alice\"]}]}}");
    }

    [Fact]
    public async Task Home_assistant_people_are_those_with_the_service_and_each_has_a_credential_name_that_the_prefix_entry_resolves()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("users.sops.yaml", "homeassistant_password_alice: fixture-alice-password\n");
        const string Declaration = """
            people:
              each:
                from: {secret: people.sops.yaml#people}
                where:
                  services.homeassistant: true
                as:
                  username: "{username}"
                  name: "{display_name}"
                  passwordRef: "HA_PERSON_{username}"
            """;
        const string Credentials = "version: 1\ncredentials:\n  HA_PERSON_*:\n    secret: users.sops.yaml#homeassistant_password_{name}\n    optional: true\n";

        store.Write("people.sops.yaml", People + "\n");
        var prepared = await store.Prepare(Credentials);
        using var scope = prepared.Enter();
        var json = TemplateRun.JsonWithoutCustody(Declaration);
        var present = SiteCustody.Read("HA_PERSON_alice");

        // Act
        var absent = SiteCustody.Read("HA_PERSON_zed");

        // Assert
        json.ShouldBe("{\"people\": [{\"username\": \"alice\", \"name\": \"Alice Example\", \"passwordRef\": \"HA_PERSON_alice\"}]}");
        present.ShouldBe("fixture-alice-password");
        absent.ShouldBeNull();
    }

    [Fact]
    public async Task A_mapping_that_a_local_file_holds_is_included_and_a_missing_one_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("local.yml", "location:\n  latitude: 1.5\n  country: ZZ\n");

        var json = await TemplateRun.Expand(store, People, "site:\n  location:\n    include:\n      file: local.yml#location\n");

        // Act
        Func<Task> missing = async () => await TemplateRun.Expand(store, People, "site:\n  location:\n    include:\n      file: local.yml#nowhere\n");

        // Assert
        json.ShouldBe("{\"site\": {\"location\": {\"latitude\": 1.5, \"country\": \"ZZ\"}}}");
        await missing.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("  HA_*:\n    secret: users.sops.yaml#a\n")]
    [InlineData("  HA_*:\n    secret: users.sops.yaml#{name}.{name}\n")]
    [InlineData("  HA_*:\n    secret: users.sops.yaml#{name}\n    env: X\n")]
    [InlineData("  HA_*:\n    secret: users.sops.yaml#{name}\n  HA_*:\n    secret: users.sops.yaml#{name}\n")]
    [InlineData("  HA_BAD NAME*:\n    secret: users.sops.yaml#{name}\n")]
    public async Task A_malformed_prefix_entry_is_refused(string entry)
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        Func<Task> prepare = async () => await store.Prepare("version: 1\ncredentials:\n" + entry);

        // Assert
        await prepare.ShouldThrow<FormatException>();
    }

    [Fact]
    public async Task A_prefix_entry_never_makes_a_key_out_of_a_name_with_other_characters_and_the_longest_prefix_wins()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("users.sops.yaml", "short_x: short\nlong_x: long\n");
        const string Credentials = "version: 1\ncredentials:\n  P_*:\n    secret: users.sops.yaml#short_{name}\n  P_Q_*:\n    secret: users.sops.yaml#long_{name}\n  P_BAD*:\n    secret: users.sops.yaml#short_{name}\n";
        var prepared = await store.Prepare(Credentials);
        using var scope = prepared.Enter();

        // Act
        Func<string?> hostile = () => SiteCustody.Read("P_BAD../x");

        // Assert
        SiteCustody.Read("P_x").ShouldBe("short");
        SiteCustody.Read("P_Q_x").ShouldBe("long");
        hostile.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("Credential P_BAD../x: the name does not make a valid encrypted key.");
    }

    [Theory]
    [InlineData("{a: 1.5}", "[\"r\"]")]
    [InlineData("{a: 1.50}", "[]")]
    [InlineData("{n: ~}", "[\"r\"]")]
    [InlineData("{a: ~}", "[]")]
    [InlineData("{l: [x, y]}", "[]")]
    [InlineData("{l: x}", "[\"r\"]")]
    [InlineData("{b: 'true'}", "[\"r\"]")]
    [InlineData("{b: {not: false}}", "[\"r\"]")]
    [InlineData("{present_missing: {present: false}}", "[\"r\"]")]
    [InlineData("{a: {present: yes}}", "!")]
    public async Task Scalars_lists_and_nulls_compare_as_they_were_written(string where, string expected)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", "rows:\n  - {id: r, a: 1.5, n: ~, l: [x, y], b: true}\n");
        var declaration = $"names:\n  each:\n    from: {{file: rows.yaml#rows}}\n    where: {where}\n    as: \"{{id}}\"\n";

        // Act
        Func<Task<string>> expand = async () => await TemplateRun.Expand(store, People, declaration);

        // Assert
        if (expected == "!")
        {
            await expand.ShouldThrow<FormatException>();
            return;
        }

        var json = await expand();
        json.ShouldBe("{\"names\": " + expected + "}");
    }

    [Theory]
    [InlineData(".", "\".\"")]
    [InlineData("1.2.3", "\"1.2.3\"")]
    [InlineData("1e999", "\"1e999\"")]
    [InlineData("-0.5", "-0.5")]
    [InlineData("2e3", "2e3")]
    public async Task Only_finite_decimal_numbers_are_written_without_quotes(string spelled, string written)
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("rows.yaml", $"rows:\n  - {{id: r, v: {spelled}}}\n");

        // Act
        var json = await TemplateRun.Expand(store, People, "values:\n  each:\n    from: {file: rows.yaml#rows}\n    as: {v: \"{v}\"}\n");

        // Assert
        json.ShouldBe("{\"values\": [{\"v\": " + written + "}]}");
    }
}
