using System.CommandLine;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    private static class ImagePublishCommand
    {
        public static Command Create(string workingDirectory, CiMachine machine)
        {
            var commitOption = JobImageCommands.Checked("--commit", "object-id", "Full commit that is checked out; the recipe comes from it.", "the full commit ID of HEAD in lowercase hexadecimal digits", ImagePublisher.IsCommit);
            var recipeOption = PathOption("--recipe", "Recipe directory relative to the root. It holds Containerfile and SHA256SUMS.", "directory");
            recipeOption.Required = true;
            var inputsOption = new Option<string>("--inputs") { Description = "Directory with the files that SHA256SUMS lists. Relative to the root.", HelpName = "directory", Required = true };
            var imageOption = JobImageCommands.Checked("--image", "registry/name:tag", "Image to push, with its tag and without a digest.", "an image as <registry>/<name>:<tag>", ImagePublisher.IsTaggedImage);
            var sourceOption = new Option<string>("--source") { Description = "Repository address that the image names as its source.", HelpName = "url" };
            sourceOption.Validators.Add(static result =>
            {
                // WHY: The value can hold a credential, so the message does not repeat it.
                if (result.GetValueOrDefault<string>() is { } value && !(Uri.TryCreate(value, UriKind.Absolute, out var address) && ImagePublisher.IsSource(address)))
                {
                    result.AddError("--source requires an absolute https address without user information, query and fragment.");
                }
            });
            var rehearsalArgument = new Argument<string[]>("rehearsal")
            {
                Description = $"After --, the program and arguments that test the built image. {ImagePublisher.ImagePlaceholder} in an argument stands for the image ID.",
                Arity = ArgumentArity.OneOrMore,
            };
            rehearsalArgument.Validators.Add(static result =>
            {
                if (result.GetValueOrDefault<string[]>() is { Length: > 0 } rehearsal && !rehearsal.Skip(1).Any(static argument => argument.Contains(ImagePublisher.ImagePlaceholder, StringComparison.Ordinal)))
                {
                    result.AddError($"The rehearsal must name {ImagePublisher.ImagePlaceholder} in an argument, or it does not test the image that was built.");
                }
            });
            var rootOption = CreateRootOption(workingDirectory);
            var command = new Command(
                "publish-image",
                "Build a job image with podman from the recipe of the checked-out commit and inputs proven by SHA256SUMS, rehearse it, push it, read it back by digest, and print <image>@sha256:<digest>.")
            {
                commitOption,
                recipeOption,
                inputsOption,
                imageOption,
                sourceOption,
                rootOption,
                rehearsalArgument,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, error) =>
                {
                    var root = rootOption.GetExistingDirectory(parseResult);
                    await new ImagePublisher(machine).Publish(
                        new ImagePublishRequest(
                            root,
                            parseResult.GetRequiredValue(commitOption),
                            parseResult.GetRequiredValue(recipeOption),
                            Path.GetFullPath(parseResult.GetRequiredValue(inputsOption), root),
                            parseResult.GetRequiredValue(imageOption),
                            parseResult.GetValue(sourceOption) is { } source ? new Uri(source) : null,
                            parseResult.GetRequiredValue(rehearsalArgument)),
                        output,
                        error,
                        ct).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false));
            return command;
        }
    }
}
