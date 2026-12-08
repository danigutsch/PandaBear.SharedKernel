# Infrastructure inventory CLI

Validate a versioned site file and generate an Ansible inventory for review. The file declares hosts, networks, roles and hardware facts. See the [synthetic site](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/samples/homelab/site.yaml) for a complete example.

Install the candidate with the repository SDK. Configure the local candidate feed in NuGet.Config and substitute its version for VERSION.

```sh
dotnet new tool-manifest
dotnet tool install PandaBear.SharedKernel.Inventory.Tool --version VERSION
dotnet tool run inventory -- validate --site site.yaml
dotnet tool run inventory -- check-secrets --site site.yaml
dotnet tool run inventory -- render --site site.yaml --connection-network management
dotnet tool run inventory -- list-documents --site site.yaml
dotnet tool run inventory -- render --site site.yaml --document group_vars/forge/service.yaml
dotnet tool run inventory -- render --site site.yaml --document .chezmoidata/service.yaml
```

The commands accept UTF-8 YAML up to 1 MiB and exit 0 on success. A validation, parsing or file error writes a diagnostic to standard error and exits 1. Successful validation is silent. Rendering writes the complete inventory to standard output. It includes private host aliases and, when a connection network is selected, addresses. Use a private destination for real inventories.

The renderer uses aliases for Ansible connections by default. With `--connection-network`, every host must have exactly one address on the named network. Rendering checks this requirement before it writes any output.

`check-secrets` resolves encrypted file paths relative to the directory containing the site YAML. Run it in a checkout under your control. It checks SOPS metadata against the group's declared public recipients. Shared files require two distinct administrator recipients. It exits 1 if a file is missing, a path follows a symbolic link, or its key holders differ from the declaration.

Use `--document` to render one of the private YAML mappings declared under `variableDocuments`. Each key is the destination relative to the consumer's inventory or chezmoi source. The tool writes to standard output. Run it from a private workspace when the site contains real data.
