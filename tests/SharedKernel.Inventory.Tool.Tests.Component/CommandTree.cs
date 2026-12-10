using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Walks a command tree.</summary>
internal static class CommandTree
{
    /// <summary>Returns the command and every command below it, with the path of each from the root.</summary>
    /// <param name="root">The root of the tree.</param>
    internal static IEnumerable<(string Path, Command Command)> Flatten(Command root)
    {
        var pending = new Stack<(string Path, Command Command)>();
        pending.Push((root.Name, root));
        while (pending.Count > 0)
        {
            var (path, command) = pending.Pop();
            yield return (path, command);
            foreach (var child in command.Subcommands)
            {
                pending.Push(($"{path} {child.Name}", child));
            }
        }
    }
}
