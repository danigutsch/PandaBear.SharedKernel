# Infrastructure inventory YAML

`InventoryYamlReader.Read(string yaml)` returns a `Result<Inventory>`. It validates the document structure and the declared host, role and network relationships. Supply one version 1 document, up to 1,048,576 UTF-16 code units. Use explicit empty sequences and mappings when there are no entries. Hardware fact names and values are scalar text. Quote literal null spellings when they represent text.

```yaml
schemaVersion: 1
networks:
  - id: lab
roles:
  - id: worker
    requiredHardwareFacts: [board]
hosts:
  - id: example-node
    roles: [worker]
    addresses:
      - network: lab
        value: 192.0.2.10
    hardwareFacts:
      board: vm
```

Fields are case-sensitive. Each mapping key must be unique. Tags, aliases, anchors and merge keys are unsupported. Unknown fields and versions return a validation error, so a newer document cannot accidentally lose settings when an older tool reads it.

`ansibleAddressVariables` maps each desired Ansible variable to a network, for example `{ansible_host: lab}`. Every host must have exactly one address on each projected network. `recipientGroups` lists groups with an `id`, a `shared` flag, and `admins` and `owners` lists of public recipients. `secrets` lists encrypted repository-relative paths and the group ID allowed to read each file, for example `[{path: secrets/example.sops.yaml, recipientGroup: operators}]`. Reading the inventory validates these declarations without opening the encrypted files.

The optional `services` sequence places typed PostgreSQL and Forgejo instances on site hosts. Database credentials use a selector into a declared encrypted file. The AppHost package documents deployment, storage and endpoint fields. [Site AppHost](../SharedKernel.SiteAppHost/README.md)

## Native variable documents

A version 1 site can declare `variableDocuments` as a mapping from consumer-relative destination to a literal YAML document. The document must have a single mapping at its root. The accepted names are `group_vars/<group>.yml`, `group_vars/<group>/<name>.yml`, and `.chezmoidata/<name>.yaml`, with either YAML extension. An Ansible group must be a declared role or `all`. Encrypted files belong under `secrets`.

| Site reference | Result |
| --- | --- |
| `!site/members role` | Sorted sequence of host aliases assigned to the role |
| `!site/address [host, network]` | The host's single IP address on that network |
| `!site/fact [host, name]` | The named hardware fact on the host |

The renderer substitutes these references only in YAML values. It retains native scalar spelling and layout, including dates, file modes, comments and Jinja expressions. Native anchors must name earlier complete values when used as aliases. Each document is limited to 32 levels and 1,048,576 characters, including the expanded content of aliases and site references. The example site shows both output formats.
