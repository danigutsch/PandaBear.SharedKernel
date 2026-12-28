using System.CommandLine;
using System.Text.RegularExpressions;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    private static partial class ImagePublishCommand
    {
        private const string UserName = "--registry-user";
        private const string VariableName = "--registry-password-variable";

        public static Command Create(string workingDirectory, CiToolServices services)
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
            var userOption = Login(UserName, "user", "User of the registry, for a login that lasts for this run. Needs " + VariableName + ".", "1 to 255 characters without a colon, white space and control characters", ImageRegistryLogin.IsUser);
            var variableOption = Login(VariableName, "name", "Environment variable that holds the password of " + UserName + ". No program that this command starts gets it.", "the name of an environment variable", static name => EnvironmentVariableName().IsMatch(name));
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
                userOption,
                variableOption,
                rootOption,
                rehearsalArgument,
            };
            command.Validators.Add(result =>
            {
                if (result.GetResult(userOption) is null != result.GetResult(variableOption) is null)
                {
                    result.AddError($"{UserName} and {VariableName} are given together or not at all.");
                }
            });
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, error) =>
                {
                    var root = rootOption.GetExistingDirectory(parseResult);
                    var login = ReadLogin(parseResult.GetValue(userOption), parseResult.GetValue(variableOption), services);
                    await error.WriteLineAsync(login is null
                        ? "Registry login: the one that podman already has."
                        : $"Registry login: user {login.User} with the password from the variable {parseResult.GetValue(variableOption)}.").ConfigureAwait(false);
                    await new ImagePublisher(services.Machine).Publish(
                        new ImagePublishRequest(
                            root,
                            parseResult.GetRequiredValue(commitOption),
                            parseResult.GetRequiredValue(recipeOption),
                            Path.GetFullPath(parseResult.GetRequiredValue(inputsOption), root),
                            parseResult.GetRequiredValue(imageOption),
                            parseResult.GetValue(sourceOption) is { } source ? new Uri(source) : null,
                            parseResult.GetRequiredValue(rehearsalArgument))
                        {
                            Login = login,
                        },
                        output,
                        error,
                        ct).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false));
            return command;
        }

        // WHY: The messages name the variable and never its value. The variable leaves this process before git, podman or the rehearsal starts.
        private static ImageRegistryLogin? ReadLogin(string? user, string? variable, CiToolServices services)
        {
            if (user is null || variable is null)
            {
                return null;
            }

            var password = services.GetEnvironmentVariable(variable);
            services.RemoveEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException($"The variable {variable} is not set or is empty.");
            }

            return ImageRegistryLogin.IsPassword(password)
                ? new ImageRegistryLogin(user, password)
                : throw new InvalidOperationException($"The variable {variable} holds a control character or more than 4096 characters.");
        }

        private static Option<string> Login(string name, string helpName, string description, string form, Func<string, bool> valid)
        {
            var option = new Option<string>(name) { Description = description, HelpName = helpName };
            option.Validators.Add(result =>
            {
                if (result.GetValueOrDefault<string>() is { } value && !valid(value))
                {
                    result.AddError($"{name} requires {form}.");
                }
            });
            return option;
        }

        [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,254}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
        private static partial Regex EnvironmentVariableName();
    }
}
