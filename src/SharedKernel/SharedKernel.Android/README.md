# PandaBear.SharedKernel.Android

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Manages an Android phone through adb and keeps the state of its apps reviewable. `dotnet phone` runs it; the
[tool README](../../../tools/SharedKernel.Android.Tool/README.md) describes the commands, the configuration, and the limits. Targets .NET 11.

| Type | Does |
| --- | --- |
| `PhoneConfiguration` | reads `.config/sharedkernel-android.json` |
| `AdbClient`, `AdbDevice` | select one authorized phone, and check that it is the expected one |
| `PackageChanges` | removes, disables, or restores the preinstalled packages of a list, with an undo receipt |
| `ObtainiumImport` | merges a declared app list with an export, as an import file or as links |
| `ObtainiumDelivery` | brings a reviewed file or its links to the phone |
| `ObtainiumMirror`, `AppExport` | read the apps that Obtainium tracks, and exports that other apps wrote (`CapturedExport`) |
| `ReleaseCheck` | compares recorded and published releases of GitHub and F-Droid with pins |
| `QrCodeImages` | draws addresses as SVG images |

The library reads no encrypted file and decides nothing about recipients: the caller supplies and stores the content.

## Example

```csharp
var configuration = await PhoneConfiguration.Read(root, cancellationToken);
var adb = AdbClient.Find(PathExecutableResolver.Default);
var phone = await adb.Select(configuration.Adb, serial: null, connect: false, cancellationToken);
if (phone.Device is { } device)
{
    var mirror = await ObtainiumMirror.Read(device, configuration.Obtainium, cancellationToken);
    Console.WriteLine($"{(mirror.IsEmpty ? "No" : "Some")} tracked apps.");
}
```

`Select` refuses a phone on the network without an expected hardware serial, which the configuration or `AdbSettings.WithHardwareSerial` supplies. `AdbDevice.Require` then makes every script check it. This tells phones
apart and does not authenticate one. Without an expected serial `Select` runs nothing on a phone on the network, also when it uses a phone on USB.

`PhoneConfiguration` validates every setting; the settings types have no public constructor.

Exceptions name positions, such as a line of a list, and never an app, a serial, an address, or anything that the phone sent.
