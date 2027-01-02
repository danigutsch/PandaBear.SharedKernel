# PandaBear.SharedKernel.Vault.Review

Terminal windows over a [SharedKernel.Vault](../SharedKernel.Vault/README.md) review session. The `review` command of the
[vault tool](../../../tools/SharedKernel.VaultManager.Tool/README.md) opens them.

```csharp
var (exitCode, workspace) = VaultReview.Prepare(arguments, prompts, Console.Error, ct);
if (workspace is not null)
{
    exitCode = ReviewTerminal.Console.Run(workspace, ct);
    VaultReview.Summarize(Console.Out, Console.Error, workspace);
}
```

- `VaultReview` checks the files, asks for the input passwords, and reports what the review saved and wrote.
- `ReviewTerminal` runs the review window and restores the terminal before it returns.
- `ReviewWorkspace` connects the review state to the decisions file and the merged export.

Messages of the window name items, keys, field paths, and counts, never a vault value.
