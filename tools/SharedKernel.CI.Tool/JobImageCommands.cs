using System.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    /// <summary>Adds the commands that check, move and publish the job images of workflow files, and that pack, fetch and upload their inputs.</summary>
    private static class JobImageCommands
    {
        public static void Add(RootCommand root, string workingDirectory, CiToolServices services)
        {
            var machine = services.Machine;
            root.Subcommands.Add(WorkflowLintCommand.Create(workingDirectory, machine));
            root.Subcommands.Add(ImagePinCommand.Create(workingDirectory, machine));
            root.Subcommands.Add(ImagePublishCommand.Create(workingDirectory, services));
            root.Subcommands.Add(ImageInputsCommands.CreatePack(workingDirectory));
            root.Subcommands.Add(ImageInputsCommands.CreateFetch(workingDirectory, services));
            root.Subcommands.Add(PackageUploadCommand.Create(workingDirectory, services));
        }

        /// <summary>Creates a required option whose value <paramref name="valid"/> accepts; another value is a command-line error that names <paramref name="form"/>.</summary>
        public static Option<string> Checked(string name, string helpName, string description, string form, Func<string, bool> valid)
        {
            var option = new Option<string>(name) { Description = description, HelpName = helpName, Required = true };
            option.Validators.Add(result =>
            {
                if (result.GetValueOrDefault<string>() is { } value && !valid(value))
                {
                    result.AddError($"{name} requires {form}: {ControlCharacters.Escape(value)}.");
                }
            });
            return option;
        }
    }
}
