using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>The original state of the packages that were changed on one phone for one user, in an owner-only directory. The phone is recorded as a digest of its hardware serial.</summary>
internal sealed class PackageReceipt
{
    /// <summary>The receipt in the state directory.</summary>
    public const string FileName = "phone-packages.json";

    /// <summary>The file that a run holds open while it changes packages.</summary>
    public const string LockName = "phone-packages.lock";

    private const int MaxBytes = 1024 * 1024;
    private const int MaxChanges = 4096;
    private const string Description = "The package receipt";

    private readonly string _directory;
    private readonly string _device;
    private readonly int _user;

    /// <summary>Opens the receipt of a phone.</summary>
    /// <exception cref="InvalidOperationException">The directory is not absolute, is a symbolic link or a file, or other accounts can use it.</exception>
    public PackageReceipt(string directory, string hardwareSerial, int user)
    {
        _directory = OwnerOnly.Resolve(directory);
        _device = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(hardwareSerial)));
        _user = user;
        OwnerOnly.CheckDirectory(_directory);
    }

    /// <summary>Gets the changed packages.</summary>
    public Dictionary<string, PackageChange> Changes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets a value indicating whether a run ever changed packages from this directory.</summary>
    public bool HasLock => File.Exists(PathOf(LockName));

    /// <summary>Keeps other runs from changing packages until the result is disposed. A preview creates nothing.</summary>
    /// <exception cref="IOException">Another run changes packages.</exception>
    public FileStream? Lock(bool apply)
    {
        try
        {
            if (!apply)
            {
                return HasLock ? new FileStream(PathOf(LockName), FileMode.Open, FileAccess.Read, FileShare.Read) : null;
            }

            OwnerOnly.CreateDirectory(_directory);
            return OwnerOnly.OpenLock(PathOf(LockName));
        }
        catch (IOException exception)
        {
            throw new IOException("Another run uses the state directory, or it cannot be written.", exception);
        }
    }

    /// <summary>Reads the receipt when there is one.</summary>
    /// <exception cref="InvalidOperationException">The receipt is invalid, belongs to another phone or user, or other accounts can read it.</exception>
    public async Task Load(CancellationToken cancellationToken)
    {
        var path = PathOf(FileName);
        if (!Path.Exists(path))
        {
            return;
        }

        OwnerOnly.CheckFile(path, Description);
        var content = await BoundedReader.ReadFile(path, MaxBytes, cancellationToken).ConfigureAwait(false) ?? throw Invalid();
        var document = StrictJson.ParseObject(content, Description);
        if (StrictJson.Number(document, "version") != 1 || document["changes"] is not JsonObject { Count: <= MaxChanges } changes)
        {
            throw Invalid();
        }

        if (StrictJson.Text(document, "device") != _device || StrictJson.Number(document, "user") != _user)
        {
            throw new InvalidOperationException($"{Description} belongs to another phone or user.");
        }

        foreach (var (package, entry) in changes)
        {
            Changes.Add(package, Change(package, entry));
        }
    }

    /// <summary>Records or forgets the change of a package on disk.</summary>
    /// <exception cref="InvalidOperationException">The receipt would hold too many packages.</exception>
    public void Record(string package, PackageChange? change, CancellationToken cancellationToken)
    {
        if (change is null)
        {
            Changes.Remove(package);
        }
        else
        {
            Changes[package] = change;
        }

        JsonObject changes = [];
        foreach (var (name, value) in Changes.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            changes.Add(name, new JsonObject { ["original"] = value.OriginalMode, ["operation"] = value.Operation });
        }

        JsonObject document = new() { ["version"] = 1, ["device"] = _device, ["user"] = _user, ["changes"] = changes };
        var content = StrictJson.Write(writer => document.WriteTo(writer));
        if (Changes.Count > MaxChanges || content.Length > MaxBytes)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{Description} holds more than {MaxChanges} packages."));
        }

        if (OperatingSystem.IsWindows())
        {
            SecureFile.WriteAllBytes(PathOf(FileName), content, overwrite: true, cancellationToken);
            return;
        }

        // WHY: The phone changes after this call, so the receipt must be on the disk before, even when this machine then crashes.
        AtomicFile.Replace(PathOf(FileName), content, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static PackageChange Change(string package, JsonNode? entry) =>
        AndroidNames.IsPackage(package)
        && entry is JsonObject { Count: 2 } change
        && StrictJson.Number(change, "original") is { } original and (0 or 1)
        && StrictJson.Text(change, "operation") is { } operation and (PackageChange.Remove or PackageChange.Disable or PackageChange.Restoring)
            ? new PackageChange(original, operation)
            : throw Invalid();

    private static InvalidOperationException Invalid() => new($"{Description} is invalid.");

    private string PathOf(string name) => RepositoryPath.Parse(name).ResolveUnder(_directory);
}
