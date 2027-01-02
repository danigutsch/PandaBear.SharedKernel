# PandaBear.SharedKernel.Vault.Workflows

The merge and the catalog apply of the [vault tool](../../../tools/SharedKernel.VaultManager.Tool/README.md), over
[SharedKernel.Vault](../SharedKernel.Vault/README.md) and its Keeper and Bitwarden providers.

```csharp
var prompts = new PasswordPrompts(VaultEnvironment.FromConsole(), ct);
int exitCode = VaultMerge.Run(arguments, Console.Out, Console.Error, prompts, ct);
```

- `VaultMerge` merges exports into one Bitwarden export. It returns `VaultMerge.DecisionsNeeded` and writes no vault while a field or a
  finding needs a decision.
- `VaultApply` applies an edited catalog to the export it was made from.
- `InputChecks` and `OutputFiles` check every file before a password is asked. An input is never overwritten.
- `PasswordPrompts` ends a run that is canceled at a prompt. Passwords are typed without an echo and never come from arguments.

Input and output problems are thrown as `IOException`, `InvalidDataException`, or `UnauthorizedAccessException`;
`InputChecks.IsFileProblem` recognizes them. Show only the type of any other exception, because its message can quote a vault value.
