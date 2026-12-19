using System.IO.Enumeration;

namespace SharedKernel.Repositories;

/// <summary>Finds repositories that somebody put between the files, and names that cannot be checked. Git would use the settings of such a repository, which can name programs to run.</summary>
internal static class NestedRepositories
{
    private static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false };

    /// <summary>Refuses a directory with a <c>.git</c> entry or a name that is not valid UTF-8 at any depth. Links are not followed.</summary>
    /// <param name="directory">The directory.</param>
    /// <exception cref="InvalidOperationException">There is one, or a directory cannot be read.</exception>
    internal static void Refuse(string directory)
    {
        var entries = new FileSystemEnumerable<string>(directory, static (ref entry) => entry.ToFullPath(), Everything)
        {
            ShouldIncludePredicate = static (ref entry) => entry.FileName.Equals(".git", StringComparison.OrdinalIgnoreCase) || !GitPath.IsValid(entry.FileName),
            ShouldRecursePredicate = static (ref entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        };
        try
        {
            if (entries.FirstOrDefault() is { } found)
            {
                GitPath.Require(found);
                throw new InvalidOperationException($"The files contain a Git repository of their own, which is not allowed: {Path.GetRelativePath(directory, found).Replace(Path.DirectorySeparatorChar, '/')}");
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException("Not all files can be read.", exception);
        }
    }
}
