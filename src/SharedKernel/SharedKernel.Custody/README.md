# PandaBear.SharedKernel.Custody

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The one way the inventory and service recovery tools take credentials from a site: the `--credentials` and
`--credentials-identity` options of the whole command tree, the versioned credentials document they name, the
encrypted site store in that document's directory with its recipient policy, and the custody of one command run. The
library is not packed. Its public surface is only what the two tools call: `CustodyOptions`, `SiteCustody`, `SiteStore`,
`SiteStoreTools`, `CustodyRefusalException`, `DeclarationRoot`, `SiteDeclarationFields` and `InputFailure`. Everything
else, including the credentials document and the recipient policy, stays internal and is visible only to tests.

- `CustodyOptions.Attach(root, tools)` adds both options to a command tree and wraps every action so that it runs
  inside the custody that the options describe. Without `--credentials` an action runs unchanged and reads its
  credentials from the environment only.
- `SiteCustody.Read(name)` returns the environment variable of that name when it is set, otherwise the source that the
  credentials document maps the name to, read the first time a command asks for it, otherwise nothing.
- `CredentialMap` reads the credentials document: UTF-8 YAML of at most 64 KiB, `version: 1`, and an optional
  `policy` that names the site declaration whose recipient groups every encrypted file must match.
- `SiteStore` decrypts one key of an encrypted file of the store through sops, from the working tree or from a
  revision, and writes only ciphertext. `SiteStoreTools` finds sops and git when a value is first needed.
- `DeclarationRoot` and `SiteDeclarationFields` check the root and the fields of every versioned declaration, and
  `InputFailure` recognizes and reports a declaration that cannot be read, the same way in both tools.

A refusal is reported as `REFUSING: <reason>` with exit code 2, and no message ever holds a value.
