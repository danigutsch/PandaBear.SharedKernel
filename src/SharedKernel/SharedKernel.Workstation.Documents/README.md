# PandaBear.SharedKernel.Workstation.Documents

Reads the documents that the `documents` section of a [workstation declaration](../SharedKernel.Workstation/README.md) names, from files
that [SOPS](../SharedKernel.Secrets.Sops/README.md) encrypts or from items of a password vault.

```csharp
DocumentReader reader = new(root, identityFile, findSops, openVault);
using var client = PackageHttp.CreateDownloadClient();
WorkstationConverge converge = new(root, host) { ReadDocuments = reader.Read };
```

- A plan checks the recipients of every file and decrypts none. An apply also decrypts the files and checks that none changed meanwhile.
- A vault item is read for a plan too, because only its value tells whether it changed.
- The decrypted text is overwritten after its use, and no message quotes a value.
