using System.CommandLine;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    private static class ImagePinCommand
    {
        public static Command Create(string workingDirectory, CiMachine machine)
        {
            var imageOption = JobImageCommands.Checked("--image", "registry/name", "Job image without tag and digest, such as registry.example/team/ci.", "an image as <registry>/<name> without tag and digest", ImagePinUpdater.IsImage);
            var tagOption = JobImageCommands.Checked("--tag", "tag", "Tag of the published image.", "an image tag", ImagePinUpdater.IsTag);
            var digestOption = JobImageCommands.Checked("--digest", "sha256:hex", "Digest of the published image, as the registry reports it.", "sha256: and 64 lowercase hexadecimal digits", ImagePinUpdater.IsDigest);
            var workflowsOption = PathOption("--workflows", "Further workflow directory relative to the root, as verify-workflows takes it.", "directory");
            var forceOption = new Option<bool>("--force") { Description = "Write the files that the preview lists. Without it the command only previews." };
            var rootOption = CreateRootOption(workingDirectory);
            var command = new Command(
                "update-image-pin",
                "Move a job image to another tag and digest in every workflow and action file of the checkout that names it, and list each changed line.")
            {
                imageOption,
                tagOption,
                digestOption,
                workflowsOption,
                forceOption,
                rootOption,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, _) => await new ImagePinUpdater(machine).Update(
                    new ImagePinRequest(
                        rootOption.GetExistingDirectory(parseResult),
                        parseResult.GetRequiredValue(imageOption),
                        parseResult.GetRequiredValue(tagOption),
                        parseResult.GetRequiredValue(digestOption),
                        parseResult.GetValue(forceOption),
                        parseResult.GetValue(workflowsOption)),
                    output,
                    ct).ConfigureAwait(false),
                ct).ConfigureAwait(false));
            return command;
        }
    }
}
