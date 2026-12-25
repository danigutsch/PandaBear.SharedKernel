using System.CommandLine;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    /// <summary>Adds the commands that check and move the job images of workflow files.</summary>
    private static class JobImageCommands
    {
        public static void Add(RootCommand root, string workingDirectory, CiMachine machine)
        {
            root.Subcommands.Add(WorkflowLintCommand.Create(workingDirectory, machine));
            root.Subcommands.Add(ImagePinCommand.Create(workingDirectory, machine));
        }
    }
}
