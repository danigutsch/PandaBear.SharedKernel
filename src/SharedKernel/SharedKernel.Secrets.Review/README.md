# PandaBear.SharedKernel.Secrets.Review

Terminal windows over the encrypted files of [SharedKernel.Secrets](../SharedKernel.Secrets/README.md). The `browse` command of the
[secrets tool](../../../tools/SharedKernel.Secrets.Tool/README.md) opens them.

```csharp
await SecretsBrowser.Run(
    repository,
    isTerminal,
    output,
    async (file, ct) => await BrowserEdit.Open(repository, file, identity, Environment.GetEnvironmentVariable, toolAssembly, ct),
    ct);
```

- `SecretsBrowser` lists the encrypted files and their public metadata. Without a terminal it writes the same metadata as text.
- `BrowserEdit` opens one file or the creation rules for review. Content stays masked until the user reveals it, and only a confirmed
  change is saved.
- `BufferEditor` is the editor that SOPS starts. The program at `toolAssembly` must call `BufferEditor.Run` when its first argument is
  `BufferEditor.Switch`.
