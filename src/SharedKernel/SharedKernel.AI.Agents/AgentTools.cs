using Microsoft.Extensions.AI;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>Creates the tools of a coding agent. Their answers are meant for a model: short, with line numbers, and clear about what was left out.</summary>
public static class AgentTools
{
    /// <summary>Creates tools that list, search and read files.</summary>
    /// <param name="workspace">The files.</param>
    /// <returns>The tools <c>list_files</c>, <c>search_files</c> and <c>read_file</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<AIFunction> ForReading(AgentWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var reader = new WorkspaceReader(workspace);
        return
        [
            AgentTool.Create(reader.List, "list_files", "Lists the files in a directory and below, sorted by path. Build output and the data of Git are left out."),
            AgentTool.Create(reader.Search, "search_files", "Finds lines in files. Returns the path, the line number and the line."),
            AgentTool.Create(reader.Read, "read_file", "Reads a part of a text file. Each line starts with its number and a tab, which are not part of the file."),
        ];
    }

    /// <summary>Creates tools that change files, as far as <see cref="AgentWorkspace.CanChange"/> allows.</summary>
    /// <param name="workspace">The files.</param>
    /// <returns>The tools <c>edit_file</c>, <c>write_file</c> and <c>delete_file</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<AIFunction> ForChanging(AgentWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var writer = new WorkspaceWriter(workspace);
        return
        [
            AgentTool.Create(writer.Edit, "edit_file", "Replaces one piece of text in a file. Read the file first."),
            AgentTool.Create(writer.Write, "write_file", "Creates a file, or replaces all of its content. Use edit_file for a small change."),
            AgentTool.Create(writer.Delete, "delete_file", "Deletes a file."),
        ];
    }

    /// <summary>Creates a tool that runs commands in a sandbox.</summary>
    /// <param name="sandbox">Where they run.</param>
    /// <param name="shell">The image, workspace and limits. Its arguments are the shell, such as <c>sh -c</c>, to which each command is added.</param>
    /// <returns>The tool <c>run_command</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static AIFunction ForCommands(ICommandSandbox sandbox, SandboxCommand shell)
    {
        ArgumentNullException.ThrowIfNull(sandbox);
        ArgumentNullException.ThrowIfNull(shell);
        return AgentTool.Create(new CommandRunner(sandbox, shell).Run, "run_command", "Runs a command in a new container without network, and returns its exit code and output. Only changes to the workspace are kept.");
    }
}
