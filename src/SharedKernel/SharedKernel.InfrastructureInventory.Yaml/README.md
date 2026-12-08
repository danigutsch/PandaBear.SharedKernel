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
