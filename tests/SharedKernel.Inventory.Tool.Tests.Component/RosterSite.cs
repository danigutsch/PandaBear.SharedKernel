namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Synthetic roster, device and topic files for a site store, and the declaration files that read them.</summary>
internal static class RosterSite
{
    /// <summary>The people: three of them, with groups and per-service flags.</summary>
    internal const string People = """
        people:
          - username: alice
            display_name: Alice Example
            email: alice@example.test
            authentik_groups: [family, admins]
            jellyfin: true
          - username: bob
            display_name: Bob Example
            email: bob@example.test
            authentik_groups: [family]
            jellyfin: true
          - username: carol
            display_name: Carol Example
            email: carol@example.test
            authentik_groups: [guests]
            jellyfin: false
        """;

    /// <summary>The devices, each owned by a person.</summary>
    internal const string Devices = """
        ntfy_devices:
          - name: phone-one
            person: bob
            servers: [primary, standby]
            password_var: phone_one_ref
          - name: tablet-two
            person: bob
            servers: [primary]
            password_var: tablet_two_ref
        """;

    /// <summary>The topics: some for everyone, some only for administrators.</summary>
    internal const string Topics = """
        ntfy_topics:
          - {server: primary, topic: alerts, audience: everyone}
          - {server: standby, topic: alerts, audience: everyone}
          - {server: primary, topic: audit, audience: admin}
          - {server: standby, topic: audit, audience: admin}
        """;

    /// <summary>The <c>members</c> template for the people command.</summary>
    internal const string MembersTemplate = """
        members:
            each:
              from:
                secret: people.sops.yaml#people
              where:
                authentik_groups: family
              as:
                username: "{username}"
                displayName: "{display_name}"
                email: "{email}"
                groups: "{authentik_groups}"
        """;

    /// <summary>The <c>devices</c> template for the ntfy command, with the audience rule.</summary>
    internal const string DevicesTemplate = """
        devices:
          each:
            from:
              file: devices.yaml#ntfy_devices
            with:
              owner:
                from:
                  secret: people.sops.yaml#people
                where:
                  username: "{person}"
            as:
              name: "{name}"
              passwordRef: "{password_var|upper}"
              reads:
                each:
                  from:
                    file: topics.yaml#ntfy_topics
                  where:
                    - server:
                        in: "{servers}"
                      audience: everyone
                    - server:
                        in: "{servers}"
                      audience: admin
                      "{owner.authentik_groups}":
                        contains: admins
                  as:
                    server: "{server}"
                    topic: "{topic}"
        """;

    /// <summary>Writes the three files into the store.</summary>
    internal static void Seed(CustodyStore store)
    {
        store.Write("people.sops.yaml", People);
        store.Write("devices.yaml", Devices);
        store.Write("topics.yaml", Topics);
    }

    /// <summary>Writes a declaration into the store's directory and returns its path.</summary>
    internal static string Declare(CustodyStore store, string name, string text)
    {
        store.Write(name, text);
        return Path.Join(store.Root, name);
    }
}
