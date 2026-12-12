# PandaBear.SharedKernel.InfrastructureInventory

Provider-neutral inventory types and validation for host, network, and role data supplied
by a consumer. It uses SharedKernel Results for validation and SharedKernel Secrets for recipient policy. The YAML reader, data storage,
renderer conventions, and package policies live outside this model.

Construct an `Inventory` from the input data and call `InventoryValidator.Validate`.
It returns a successful result or an invalid result with field errors that identify the
input locations. Network and role identifiers are compared ordinally. Addresses are
compared as numeric IP addresses within each declared network. Supply IPv4 in dotted-decimal
form and IPv6 without brackets, ports or a zone identifier. Roles declare the hardware
fact names they require, and each host supplies its own fact values.

A provider is responsible for parsing its source format into the inventory model. Call
the validator before generating output or applying a host configuration.

`AnsibleInventoryRenderer.Render` validates the model and emits a static inventory for
Ansible's YAML inventory plugin. Save the output as `inventory.json`. Hosts and groups
are sorted ordinally, and each role becomes a group under `all`. Pass a declared network
to set `ansible_host` from exactly one address per host on that network. Without a
network or a declared `ansible_host` variable, Ansible connects using the host aliases. Declare `AnsibleAddressVariables` to project addresses from more networks into named host variables. Keep rendered inventories in the
consumer's private environment because the document includes host identities.

The optional `recipientGroups` and `secrets` declarations describe repository-relative SOPS files. Each group has an ID, a `shared` flag, and separate `admins` and `owners` lists of public age recipients. List the owning person or host under `owners`. Mark shared custody explicitly, including files used by several services under one owner. More than one owner recipient also implies shared custody. Such a group requires two distinct admin recipients regardless of how many owners it has. Assign each encrypted file exactly once using `path` and `recipientGroup`. Validation checks these declarations in memory. The SOPS provider checks the files against their declared access.

`SyncthingDeviceId.IsValid` accepts only a canonical native Syncthing device ID: eight dash-separated groups of seven
base32 characters with a valid Luhn mod 32 check digit after each 13 characters. The validator applies it to the Syncthing
identities and peers of the inventory. `SyncthingDeviceId.MatchesFingerprint` also checks that an ID encodes a given SHA-256
certificate fingerprint, as a restore does before it trusts a device certificate.
