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

## Provision an Ubuntu service host

A host can declare management access alongside its addresses and hardware facts. The network selects exactly one controller-reachable address. Keep the independently recorded Ed25519 host entry in the site directory and supply the absolute SSH identity path through the declared environment variable.

```yaml
management:
  network: controller
  port: 22
  user: provisioner
  knownHostsFile: trust/node.host
  identityEnvironment: LAB_NODE_LOGIN
  project: lab-services
  stagingRoot: /home/provisioner/staging
  stateRoot: /var/lib/lab-deployment
```

The same commands apply after a blank-disk installation or when adopting an existing Ubuntu server. The selected login must have noninteractive sudo for package administration and Docker daemon queries.

```sh
dotnet tool run inventory -- host plan --site site.yaml --host node
dotnet tool run inventory -- host apply --site site.yaml --host node
dotnet tool run inventory -- host verify --site site.yaml --host node
```

Plan reads the package database. An empty plan produces no output. Apply installs the Docker runtime and Compose plugin, and reads back their state. Verify checks the pinned login, package database, server version and native Compose version independently. For a disconnected guest, pass both `--apt-lock` and `--guest-archive-directory` to apply. The authenticated lock resides on the controller and the matching archives reside on the guest.
