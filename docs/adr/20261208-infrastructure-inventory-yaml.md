# YAML input for infrastructure inventory

Accepted 2026-12-08. Updated 2026-12-09.

Site owners supply versioned YAML. Inventory readers need to detect duplicate fields and constrain nesting before validating names, relationships and hardware selectors. Native variable rendering and installer guard insertion also need the offsets of values in the original text so they can preserve comments, quoting and indentation.

## Decision

Use the repository-owned configuration reader in `SharedKernel.ConfigurationFiles.Yaml`. Its grammar covers block and flow collections, plain and quoted text, literal and folded blocks, and single-document boundaries. It retains tag and anchor declarations as syntax. Each consumer decides which declarations its format permits. The reader bounds the input and nesting and reports malformed input without including its contents.

The inventory schema accepts scalar text, sequences and mappings with distinct ordinary keys. The variable renderer separately checks declared site references, alias ordering, native merge shapes, and expanded size. The installer uses the same source offsets to insert the disk check at the start of its command list.

The earlier implementation used the SharpYaml event parser. Owning the supported syntax removes the external parser package from the inventory and installer dependency graphs. The reader lives in the existing configuration package so other site tools can use the same syntax without another package to distribute.
