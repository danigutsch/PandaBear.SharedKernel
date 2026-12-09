namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The synthetic declaration, registry and runbook of the registry reference tests. The registry holds names and metadata and never a value.</summary>
internal static class SecretsDocDeclarations
{
    /// <summary>The begin marker line.</summary>
    internal const string Begin = "<!-- BEGIN GENERATED registry (example) -->";

    /// <summary>The end marker line.</summary>
    internal const string End = "<!-- END GENERATED registry -->";

    /// <summary>The declaration: two tables, whose paper rules differ, with flags and counts.</summary>
    internal const string Declaration = """
        version: 1
        document:
          registry: registry.yml
          target: docs/runbook.md
          begin: "<!-- BEGIN GENERATED registry (example) -->"
          end: "<!-- END GENERATED registry -->"
          empty: "-"
          preamble:
            - "_Rendered from the registry; edit the registry, never this section._"
            - ""
            - "Rule: as much as possible in the vault, nothing only in the vault."
          tables:
            - list: stored
              heading: "### Stored secrets"
              conditions:
                onPaper:
                  truthy: packet
                vaultOnly:
                  all:
                    - any:
                        - truthy: vault_shared
                        - truthy: vault_person
                    - not:
                        ref: onPaper
              counts:
                - label: vault-shared
                  when:
                    truthy: vault_shared
                - label: on the packet
                  when:
                    ref: onPaper
                - label: reachable only through the vault
                  when:
                    ref: vaultOnly
                - label: coupled
                  when:
                    truthy: rotation.coupled
              columns:
                - header: Key
                  field: key
                  code: true
                  required: true
                - header: Store
                  field: file
                  code: true
                - header: Origin
                  field: origin
                - header: Flags
                  flags:
                    - text: vault
                      when:
                        truthy: vault_shared
                    - text: "vault:{vault_person}"
                      when:
                        truthy: vault_person
                    - text: packet
                      when:
                        ref: onPaper
                    - text: vault-only
                      when:
                        ref: vaultOnly
                    - text: coupled
                      when:
                        truthy: rotation.coupled
                    - text: "max-age {max_age_days}d"
                      when:
                        truthy: max_age_days
                - header: Rotate
                  field: rotate
                  limit: 40
            - list: unstored
              heading: "### Unstored secrets"
              conditions:
                onPaper:
                  notFalse: printable
              counts:
                - label: reachable only through the vault
                  when:
                    all:
                      - truthy: vault_shared
                      - not:
                          ref: onPaper
              columns:
                - header: Name
                  field: name
                - header: Where
                  field: location
                - header: Flags
                  flags:
                    - text: vault
                      when:
                        truthy: vault_shared
                    - text: vault-only
                      when:
                        all:
                          - truthy: vault_shared
                          - not:
                              ref: onPaper
        """;

    /// <summary>The registry.</summary>
    internal const string Registry = """
        stored:
          - key: db_password
            file: apps.sops.yml
            origin: repo
            rotate: "rotate | then restart"
            vault_shared: true
            packet: true
            rotation:
              coupled: true
          - key: api_token
            file: apps.sops.yml
            origin: external
            vault_person: alice
            max_age_days: 365
            rotate: "ask the vendor to reissue the token and then update every consumer that still holds the old one"
          - key: machine_id
            file: hosts.sops.yml
            origin: repo
        unstored:
          - name: Mail account password
            location: packet
            vault_shared: true
          - name: Admin console password
            location: vault
            vault_shared: true
            printable: false
        """;

    /// <summary>A declaration of one table of <c>items</c>, with the markers <c>BEGIN</c> and <c>END</c>, whose settings and table body the caller supplies.</summary>
    /// <param name="settings">Extra document keys, each on a line indented by two spaces.</param>
    /// <param name="begin">The begin marker line, as the YAML text of the value.</param>
    /// <param name="table">The keys of the one table after its list, each on a line indented by six spaces.</param>
    internal static string Small(string settings, string table, string begin = "BEGIN")
        => $"version: 1\ndocument:\n  registry: registry.yml\n  target: docs/runbook.md\n  begin: {begin}\n  end: END\n{settings}  tables:\n    - list: items\n{table}";

    /// <summary>Creates a site with a registry and a runbook. An empty runbook is a stale block between the markers.</summary>
    internal static SecretsFixture Site(string runbook = "", string registry = Registry)
    {
        var fixture = new SecretsFixture();
        fixture.Write("registry.yml", registry);
        fixture.Write("docs/runbook.md", runbook.Length == 0 ? Runbook() : runbook);
        return fixture;
    }

    /// <summary>A runbook around a stale block.</summary>
    internal static string Runbook(string block = "stale line") => $"# Runbook\n\nBefore.\n\n{Begin}\n{block}\n{End}\n\nAfter.\n";

    /// <summary>The block that the declaration renders from the registry, including both markers.</summary>
    internal const string Rendered = """
        <!-- BEGIN GENERATED registry (example) -->

        _Rendered from the registry; edit the registry, never this section._

        Rule: as much as possible in the vault, nothing only in the vault.

        ### Stored secrets (3: 1 vault-shared, 1 on the packet, 1 reachable only through the vault, 1 coupled)

        | Key | Store | Origin | Flags | Rotate |
        |---|---|---|---|---|
        | `db_password` | `apps.sops.yml` | repo | vault, packet, coupled | rotate \| then restart |
        | `api_token` | `apps.sops.yml` | external | vault:alice, vault-only, max-age 365d | ask the vendor to reissue the token and… |
        | `machine_id` | `hosts.sops.yml` | repo | - |  |

        ### Unstored secrets (2: 1 reachable only through the vault)

        | Name | Where | Flags |
        |---|---|---|
        | Mail account password | packet | vault |
        | Admin console password | vault | vault, vault-only |

        <!-- END GENERATED registry -->
        """;
}
