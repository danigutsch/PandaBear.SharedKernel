# Packaged quality sample

A test project that gets the analyzers, the code fixes and the test support of SharedKernel as packages, the way another repository
does. The package consumption check copies it out of this repository, restores it from a candidate, builds it with warnings as errors
and runs its tests. The build fails when a package does not bring its analyzer, or when
`PandaBear.SharedKernel.GovernedLiterals.Build` records no compiler inputs.

```sh
dotnet run --project samples/PackagedQuality/PackagedQuality.Sample -c Release
```
