using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.AI.Agents;

/// <summary>Checks skills that were installed from elsewhere against a lock file, so that a changed skill is not loaded.</summary>
public static class SkillLock
{
    /// <summary>The name of the lock file in the directory of the skills.</summary>
    public const string FileName = "skills.lock.json";

    private const int Version = 1;
    private const int HashDigits = 64;
    private const string Prefix = "The lock file of the skills ";

    /// <summary>Compares each skill of a directory with the lock file in it.</summary>
    /// <param name="directory">The directory with one directory for each skill and the lock file.</param>
    /// <returns>The skills that match, and the ones that do not. Without a lock file no skill matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The lock file has a mistake. Then no skill of the directory can be trusted.</exception>
    public static SkillLockResult Verify(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var path = Path.Join(directory, FileName);
        var entries = File.Exists(path) ? Read(BoundedReader.ReadAllBytes(path, BoundedReader.ReportFileLimit)) : [];
        var verified = new HashSet<string>(StringComparer.Ordinal);
        var refused = new List<SkillLockProblem>();
        var present = Directory.Exists(directory) ? Directory.GetDirectories(directory).Select(static found => Path.GetFileName(found)).ToHashSet(StringComparer.Ordinal) : [];
        foreach (var name in present.Union(entries.Select(static entry => entry.Name), StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var entry = entries.FirstOrDefault(entry => entry.Name == name);
            var reason = ProblemOf(Path.Join(directory, name), entry, present.Contains(name));
            if (reason is null)
            {
                verified.Add(name);
            }
            else
            {
                refused.Add(new SkillLockProblem(name, reason));
            }
        }

        return new SkillLockResult(verified, refused, entries);
    }

    /// <summary>Returns the SHA-256 of a skill: of the path, the length and the bytes of each file, in the order of paths.</summary>
    /// <param name="skillDirectory">The directory of the skill.</param>
    /// <returns>The hash as 64 lower-case hex digits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="skillDirectory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The skill has a link, whose target is not part of the skill.</exception>
    public static string Hash(string skillDirectory)
    {
        ArgumentNullException.ThrowIfNull(skillDirectory);
        if (LinkIn(skillDirectory) is { } link)
        {
            throw new InvalidDataException($"The skill has a link: {link}.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var files = Directory.EnumerateFiles(skillDirectory, "*", SearchOption.AllDirectories)
            .Select(file => (Path: Path.GetRelativePath(skillDirectory, file).Replace('\\', '/'), File: file))
            .OrderBy(static file => file.Path, StringComparer.Ordinal);
        foreach (var (relative, file) in files)
        {
            var bytes = BoundedReader.ReadAllBytes(file, BoundedReader.ReportFileLimit);

            // WHY: The zero bytes and the length keep two different sets of files from giving the same stream of bytes.
            hash.AppendData(Encoding.UTF8.GetBytes($"{relative}\0{bytes.Length}\0"));
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static string? ProblemOf(string skill, SkillLockEntry? entry, bool isPresent)
    {
        if (!isPresent)
        {
            return "Its directory is missing.";
        }

        if (entry is null)
        {
            return "The lock file does not name it.";
        }

        if (new DirectoryInfo(skill).LinkTarget is not null)
        {
            return "It is a link.";
        }

        if (LinkIn(skill) is { } link)
        {
            return $"It has a link: {link}.";
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(skill)), Encoding.ASCII.GetBytes(entry.Sha256)) ? null : "Its content does not match the lock file.";
    }

    private static string? LinkIn(string directory)
    {
        // WHY: The walk stops at a link, so nothing outside the skill is ever read.
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None, ReturnSpecialDirectories = false };
        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options).OrderBy(static entry => entry.FullName, StringComparer.Ordinal))
        {
            if (entry.LinkTarget is not null)
            {
                return Path.GetRelativePath(directory, entry.FullName).Replace('\\', '/');
            }
        }

        return null;
    }

    private static List<SkillLockEntry> Read(byte[] bytes)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(Prefix + "is not JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object)
            {
                throw new InvalidDataException(Prefix + "must be an object.");
            }

            if (!root.TryGetProperty("version", out var version) || !version.TryGetInt32(out var number) || number != Version)
            {
                throw new InvalidDataException(Prefix + $"has version {(version.ValueKind is JsonValueKind.Undefined ? "none" : version.GetRawText())}, and only version {Version} is known.");
            }

            if (!root.TryGetProperty("skills", out var skills) || skills.ValueKind is not JsonValueKind.Object)
            {
                throw new InvalidDataException(Prefix + "has no \"skills\".");
            }

            return [.. skills.EnumerateObject().Select(static skill => Entry(skill)).OrderBy(static entry => entry.Name, StringComparer.Ordinal)];
        }
    }

    private static SkillLockEntry Entry(JsonProperty skill)
    {
        var name = skill.Name;
        if (name.Length == 0 || name is "." or ".." || name.AsSpan().IndexOfAny('/', '\\') >= 0)
        {
            throw new InvalidDataException(Prefix + $"has a name that is no directory name: \"{name}\".");
        }

        var source = Text(skill.Value, "source") ?? throw new InvalidDataException(Prefix + $"has no source for \"{name}\".");
        var commit = Text(skill.Value, "commit") ?? throw new InvalidDataException(Prefix + $"has no commit for \"{name}\".");
        var hash = Text(skill.Value, "sha256");
        if (hash is null || hash.Length != HashDigits || !hash.All(static digit => char.IsAsciiHexDigitLower(digit)))
        {
            throw new InvalidDataException(Prefix + $"has no SHA-256 of {HashDigits} hex digits for \"{name}\".");
        }

        return new SkillLockEntry(name, source, commit, hash);
    }

    private static string? Text(JsonElement skill, string name) =>
        skill.ValueKind is JsonValueKind.Object && skill.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
