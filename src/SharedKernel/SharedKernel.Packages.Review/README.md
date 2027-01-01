# PandaBear.SharedKernel.Packages.Review

A terminal window over the package state of [SharedKernel.Packages](../SharedKernel.Packages/README.md). The `review` command of the
[packages tool](../../../tools/SharedKernel.Packages.Tool/README.md) opens it.

```csharp
PackageReviewSession session = new(declared, plan, updates, edit);
var exitCode = PackageReviewTerminal.Console.Run(session, ct);
await session.SaveConfirmedEdit(ct);
```

- `PackageReviewSession` holds the observed state and the edit that the user confirmed. `SaveConfirmedEdit` writes that edit to the
  declaration.
- `PackageReviewTerminal` runs the window. `IsInteractive` says whether input and output are a terminal; the caller checks it first.
- The window lists the managers and shows the differences and update decisions of the selected one.
