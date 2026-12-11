# YAML input for infrastructure inventory

Accepted 2026-12-08. Updated 2026-12-11.

Site owners supply versioned YAML. Inventory readers need to detect duplicate fields and constrain nesting before validating names, relationships and hardware selectors. Native variable rendering and installer guard insertion also need the offsets of values in the original text so they can preserve comments, quoting and indentation.

## Decision

Use the repository-owned configuration reader in `SharedKernel.ConfigurationFiles.Yaml`. Its grammar covers block and flow collections, plain and quoted text, literal and folded blocks, and single-document boundaries. It retains tag and anchor declarations as syntax. Each consumer decides which declarations its format permits. The reader bounds the input and nesting and reports malformed input without including its contents.

The inventory schema accepts scalar text, sequences and mappings with distinct ordinary keys. The variable renderer separately checks declared site references, alias ordering, native merge shapes, and expanded size. The installer uses the same source offsets to insert the disk check at the start of its command list.

## Rejected alternative

The SharpYaml event parser, which the earlier implementation used. Owning the supported syntax removes the external parser package from the inventory and installer dependency graphs. The reader lives in the existing configuration package so other site tools can use the same syntax without another package to distribute.

## Cost

- The repository owns the YAML grammar: its parser bugs, its security bounds, and every syntax a site file needs that the reader does not support yet.
- The supported syntax is a subset of YAML, so a file that another YAML tool reads can be refused here.
- `SharedKernel.Secrets` reads the `sops` block of encrypted files with this reader through a thin SOPS layer. The layer keeps the line scan that finds exactly one `sops:` block and leaves the data lines as text, and it refuses every construct inside the block that SOPS does not write. A change to this reader can therefore change which encrypted files the secrets engine accepts; the Secrets tests pin that behaviour.
