using System.Net.Http.Headers;
using System.Reflection;

namespace SharedKernel.CommandLine;

/// <summary>Names a command-line tool and its version in the requests that it sends.</summary>
public static class ToolUserAgent
{
    /// <summary>Returns <c>&lt;name&gt;/&lt;version&gt;</c>, with the informational version of <paramref name="tool"/> without its build metadata.</summary>
    /// <param name="name">The product name, such as <c>sharedkernel-ci</c>.</param>
    /// <param name="tool">The assembly of the tool.</param>
    /// <returns>The user agent. Its version is <c>0</c> when the assembly has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tool"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    /// <exception cref="FormatException"><paramref name="name"/> is not a product name.</exception>
    public static ProductInfoHeaderValue Create(string name, Assembly tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        return new ProductInfoHeaderValue(name, tool.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0");
    }
}
