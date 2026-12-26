using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Keeps the files of one engine identity in a private directory and replaces them as a whole. A run that stops halfway leaves the old or
/// the new files, and the next run completes the replacement. A file that is not part of an identity stops every change.
/// </summary>
internal sealed class EngineIdentityStore
{
    private const string Receipt = "activated.sha256";

    private readonly EngineRole _role;
    private readonly string _root;
    private readonly string[] _parents;
    private readonly EngineFileAccess _access = EngineFileAccess.Current();
    private readonly string _parent;
    private readonly string _transaction;
    private readonly string _pending;
    private readonly string _previous;
    private readonly string _lock;

    /// <summary>Creates the store below the home directory of the server, or below the local application data of the client.</summary>
    /// <exception cref="InvalidOperationException">The root is not an absolute path.</exception>
    public EngineIdentityStore(EngineRole role, string root)
    {
        _role = role;
        _root = Path.IsPathFullyQualified(root) ? root : throw new InvalidOperationException("The account has no directory for the engine identity.");
        _parents = role == EngineRole.Server ? [".config", "sharedkernel-workstation"] : ["SharedKernel.Workstation"];
        _parent = Path.Join([root, .. _parents]);
        Active = Path.Join(_parent, "engine");
        _transaction = Path.Join(_parent, ".engine-identity");
        _pending = Path.Join(_transaction, "pending");
        _previous = Path.Join(_transaction, "previous");
        _lock = Path.Join(_transaction, "lock");
    }

    /// <summary>Gets the directory of the installed files.</summary>
    public string Active { get; }

    /// <summary>Gets what swaps two directories in one step, or returns <see langword="false"/> where that is not possible.</summary>
    internal Func<string, string, bool> Exchange { get; init; } = AtomicExchange.TryExchange;

    /// <summary>Gets what gives a directory another name.</summary>
    internal Action<string, string> Move { get; init; } = Directory.Move;

    /// <summary>
    /// Takes the lock that keeps two runs apart until the result is disposed. Without <paramref name="create"/> it creates nothing, and
    /// returns <see langword="null"/> when no run ever took the lock.
    /// </summary>
    /// <exception cref="IOException">Another run has the lock.</exception>
    public FileStream? Acquire(bool create)
    {
        CheckParents(create);
        if (!Directory.Exists(_transaction))
        {
            if (!create)
            {
                return null;
            }

            _access.CreateDirectory(_transaction);
        }

        _access.RequireDirectory(_transaction);
        return create ? _access.OpenPrivate(_lock, FileMode.OpenOrCreate)
            : File.Exists(_lock) ? _access.OpenPrivate(_lock, FileMode.Open)
            : null;
    }

    /// <summary>Reads and checks the installed identity.</summary>
    /// <returns>The identity, or <see langword="null"/> when a file is missing.</returns>
    /// <exception cref="InvalidOperationException">A file or a certificate is not valid.</exception>
    public EngineIdentity? Read(string clientName)
    {
        CheckParents(create: false);
        if (!Directory.Exists(Active))
        {
            return null;
        }

        Inspect(Active);
        var names = EngineIdentity.Names(_role);
        return Text(names.Ca) is { } ca && Text(names.Certificate) is { } certificate && Text(names.PrivateKey) is { } privateKey
            ? EngineIdentity.Create(ca, certificate, privateKey, _role, clientName)
            : null;
    }

    /// <summary>Reports whether exactly this identity is installed and no replacement is unfinished.</summary>
    public bool IsInstalled(EngineIdentity identity)
    {
        InspectTransaction();
        return Matches(Active, identity) && !Directory.Exists(_pending) && !Directory.Exists(_previous);
    }

    /// <summary>Installs an identity. The caller has the lock.</summary>
    /// <exception cref="InvalidOperationException">A directory has a file that is not part of an identity, or something is not private.</exception>
    /// <exception cref="IOException">The files cannot be written or do not read back.</exception>
    public void Install(EngineIdentity identity)
    {
        if (IsInstalled(identity))
        {
            return;
        }

        Recover(identity);
        if (IsInstalled(identity))
        {
            return;
        }

        Stage(identity);
        Publish();
        if (!Matches(Active, identity))
        {
            throw new IOException("The engine identity did not read back after its installation.");
        }

        Remove(_pending);
        Remove(_previous);
    }

    /// <summary>Returns what the service that uses the identity was last started with, or <see langword="null"/>.</summary>
    public string? ReadReceipt() => Text(Receipt);

    /// <summary>Records what the service that uses the identity was started with. A new identity has no record. The caller has the lock.</summary>
    public void WriteReceipt(string revision)
    {
        using var stream = _access.OpenPrivate(Path.Join(Active, Receipt), FileMode.Create);
        stream.Write(Encoding.ASCII.GetBytes(revision));
        stream.Flush(flushToDisk: true);
    }

    private static bool IsKey(string name) => name.EndsWith("key.pem", StringComparison.Ordinal);

    private void CheckParents(bool create)
    {
        if (!Directory.Exists(_root))
        {
            throw new InvalidOperationException($"{_root} does not exist.");
        }

        var isEnclosed = _access.CheckAncestor(_root, isEnclosed: false);
        var path = _root;
        foreach (var name in _parents)
        {
            path = Path.Join(path, name);
            if (Directory.Exists(path))
            {
                isEnclosed = _access.CheckAncestor(path, isEnclosed);
            }
            else if (create)
            {
                _access.CreateDirectory(path);
                isEnclosed = true;
            }
        }
    }

    /// <summary>Brings an interrupted replacement to a state in which either the old or the new files are active.</summary>
    private void Recover(EngineIdentity identity)
    {
        if (Directory.Exists(_previous))
        {
            // WHY: Without an exchange, a process can stop after either rename. The old files stay until the new ones are in place.
            if (Matches(Active, identity))
            {
                Remove(_previous);
            }
            else
            {
                if (Directory.Exists(Active))
                {
                    Inspect(Active);
                    Remove(_pending);
                    Directory.Move(Active, _pending);
                }

                Directory.Move(_previous, Active);
            }
        }

        if (Directory.Exists(Active))
        {
            Inspect(Active);
        }

        Remove(_pending);
    }

    private void Stage(EngineIdentity identity)
    {
        _access.CreateDirectory(_pending);
        foreach (var name in identity.Files.Keys)
        {
            using var stream = _access.OpenPrivate(Path.Join(_pending, name), FileMode.CreateNew);
            var content = identity.Content(name);
            try
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(content);
            }
        }
    }

    private void Publish()
    {
        var replaces = Directory.Exists(Active);
        if (replaces && Exchange(_pending, Active))
        {
            return;
        }

        if (replaces)
        {
            Move(Active, _previous);
        }

        try
        {
            Move(_pending, Active);
        }
        catch
        {
            if (!Directory.Exists(Active) && Directory.Exists(_previous))
            {
                Directory.Move(_previous, Active);
            }

            throw;
        }
    }

    /// <summary>Refuses anything in the directory of the replacement that this store did not put there.</summary>
    private void InspectTransaction()
    {
        if (!Directory.Exists(_transaction))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFileSystemEntries(_transaction).Where(path => path != _lock))
        {
            if (path != _pending && path != _previous)
            {
                throw Foreign(path);
            }

            Inspect(path);
        }
    }

    private void Inspect(string directory)
    {
        _access.RequireDirectory(directory);
        var names = EngineIdentity.Names(_role);
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            var name = Path.GetFileName(path);
            if (name != names.Ca && name != names.Certificate && name != names.PrivateKey && !(_role == EngineRole.Server && name == Receipt))
            {
                throw Foreign(path);
            }

            CryptographicOperations.ZeroMemory(_access.Read(path, isPublic: !IsKey(name)));
        }
    }

    private bool Matches(string directory, EngineIdentity identity)
    {
        if (!Directory.Exists(directory))
        {
            return false;
        }

        Inspect(directory);
        return identity.Files.Keys.All(name =>
        {
            var desired = identity.Content(name);
            var installed = _access.Read(Path.Join(directory, name), isPublic: !IsKey(name));
            try
            {
                return installed is not null && CryptographicOperations.FixedTimeEquals(installed, desired);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(installed);
                CryptographicOperations.ZeroMemory(desired);
            }
        });
    }

    private void Remove(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        Inspect(directory);
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            File.Delete(path);
        }

        Directory.Delete(directory);
    }

    private string? Text(string name)
    {
        var content = _access.Read(Path.Join(Active, name), isPublic: !IsKey(name));
        if (content is null)
        {
            return null;
        }

        try
        {
            return Encoding.ASCII.GetString(content);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    private static InvalidOperationException Foreign(string path) => new($"{path} is not a file of an engine identity. Check it and remove it first.");
}
