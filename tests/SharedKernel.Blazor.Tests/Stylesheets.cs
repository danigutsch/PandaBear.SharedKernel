using System.Text.RegularExpressions;

namespace SharedKernel.Blazor.Tests;

/// <summary>Locates and reads the stylesheets that the package ships as static web assets.</summary>
internal static partial class Stylesheets
{
    /// <summary>The stylesheet of the package's components.</summary>
    public const string Components = "components.css";

    /// <summary>The baseline stylesheet of an admin page.</summary>
    public const string Admin = "admin.css";

    /// <summary>Gets the directory of the package project.</summary>
    /// <returns>The absolute directory.</returns>
    public static string ProjectDirectory() =>
        Path.Combine(Testing.RepositoryRoot.Locate("SharedKernel.slnx"), "src", "SharedKernel", "SharedKernel.Blazor");

    /// <summary>Reads a stylesheet without its comments.</summary>
    /// <param name="name">The file name under <c>wwwroot</c>.</param>
    /// <returns>The stylesheet.</returns>
    public static string Read(string name) =>
        CommentPattern().Replace(File.ReadAllText(Path.Combine(ProjectDirectory(), "wwwroot", name)), string.Empty);

    /// <summary>Reads what stands before each top-level block or statement of a stylesheet.</summary>
    /// <param name="css">The stylesheet without comments.</param>
    /// <returns>The trimmed preludes, in source order.</returns>
    public static IReadOnlyList<string> TopLevel(string css)
    {
        var preludes = new List<string>();
        var depth = 0;
        var start = 0;
        for (var index = 0; index < css.Length; index++)
        {
            switch (css[index])
            {
                case '{' when depth++ == 0:
                case ';' when depth == 0:
                    preludes.Add(css[start..index].Trim());
                    start = index + 1;
                    break;
                case '}' when --depth == 0:
                    start = index + 1;
                    break;
                default:
                    break;
            }
        }

        var rest = css[start..].Trim();
        if (rest.Length > 0)
        {
            preludes.Add(rest);
        }

        return preludes;
    }

    /// <summary>Reads the values of the declarations that limit a width.</summary>
    /// <param name="css">The stylesheet without comments.</param>
    /// <returns>The trimmed values, in source order.</returns>
    public static IReadOnlyList<string> WidthLimits(string css) =>
        [.. WidthLimitPattern().Matches(css).Select(match => match.Groups[1].Value.Trim())];

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"(?<![\w-])max-(?:width|inline-size)\s*:\s*([^;}]+)")]
    private static partial Regex WidthLimitPattern();
}
