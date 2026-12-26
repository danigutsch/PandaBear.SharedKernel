using System.CommandLine;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    /// <summary>Creates the commands that pack the inputs of a job image into one archive and fetch them from a pinned address.</summary>
    private static class ImageInputsCommands
    {
        private const string ChecksumsDescription = "SHA256SUMS of the image recipe, which lists every input as <SHA-256>  <relative path>. Relative to the current directory.";
        private const string AddressForm = "--url requires an absolute HTTPS address without user information or a fragment.";
        private const int Mebibyte = 1024 * 1024;

        public static Command CreatePack(string workingDirectory)
        {
            var checksumsOption = Required("--checksums", ChecksumsDescription, "file");
            var inputsOption = Required("--inputs", "Directory that holds the listed files. Relative to the current directory.", "directory");
            var outputOption = Required("--output", "Archive file to write. Relative to the current directory.", "file");
            var command = new Command(
                "pack-image-inputs",
                "Verify the inputs of a job image against SHA256SUMS, then write them as one reproducible tar archive and print its SHA-256.")
            {
                checksumsOption,
                inputsOption,
                outputOption,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, _) => await ImageInputsArchive.Pack(
                    Path.GetFullPath(parseResult.GetRequiredValue(checksumsOption), workingDirectory),
                    Path.GetFullPath(parseResult.GetRequiredValue(inputsOption), workingDirectory),
                    Path.GetFullPath(parseResult.GetRequiredValue(outputOption), workingDirectory),
                    output,
                    ct).ConfigureAwait(false),
                ct).ConfigureAwait(false));
            return command;
        }

        public static Command CreateFetch(string workingDirectory, CiToolServices services)
        {
            var urlOption = new Option<Uri>("--url")
            {
                Description = "HTTPS address of the archive that pack-image-inputs wrote. It is requested without credentials.",
                HelpName = "url",
                Required = true,
                CustomParser = static result =>
                {
                    // WHY: The value is not repeated in the error, because an address with user information holds a secret.
                    if (result.Tokens is [{ Value: var text }]
                        && Uri.TryCreate(text, UriKind.Absolute, out var address)
                        && address.Scheme == Uri.UriSchemeHttps
                        && address.UserInfo.Length == 0
                        && address.Fragment.Length == 0)
                    {
                        return address;
                    }

                    result.AddError(AddressForm);
                    return null;
                },
            };
            var sha256Option = JobImageCommands.Checked(
                "--sha256", "hex", "SHA-256 of the archive, as pack-image-inputs printed it.", "64 lowercase hexadecimal digits", IsSha256);
            var checksumsOption = Required("--checksums", ChecksumsDescription, "file");
            var outputOption = Required("--output", "Directory to create for the inputs; it must not exist. Relative to the current directory.", "directory");
            var maxOption = new Option<int>("--max-mib")
            {
                Description = "Largest accepted archive in MiB.",
                HelpName = "mebibytes",
                DefaultValueFactory = static _ => 1024,
            };
            maxOption.Validators.Add(static result =>
            {
                if (result.GetValueOrDefault<int>() < 1)
                {
                    result.AddError("--max-mib requires a positive whole number.");
                }
            });
            var command = new Command(
                "fetch-image-inputs",
                "Download the archive of a job image's inputs, require its SHA-256, and write exactly the files that SHA256SUMS lists, each checked against its hash, into a new directory.")
            {
                urlOption,
                sha256Option,
                checksumsOption,
                outputOption,
                maxOption,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, _) => await new ImageInputsArchive(services.CreateDownloadHandler, CiToolServices.UserAgent)
                {
                    Limits = services.DownloadLimits,
                    DownloadTimeProvider = services.DownloadTimeProvider,
                }.Fetch(
                    new ImageInputsRequest(
                        parseResult.GetRequiredValue(urlOption),
                        parseResult.GetRequiredValue(sha256Option),
                        Path.GetFullPath(parseResult.GetRequiredValue(checksumsOption), workingDirectory),
                        Path.GetFullPath(parseResult.GetRequiredValue(outputOption), workingDirectory),
                        (long)parseResult.GetValue(maxOption) * Mebibyte),
                    output,
                    ct).ConfigureAwait(false),
                ct).ConfigureAwait(false));
            return command;
        }

        private static Option<string> Required(string name, string description, string helpName)
        {
            var option = PathOption(name, description, helpName);
            option.Required = true;
            return option;
        }

        private static bool IsSha256(string value) => value.Length == 64 && value.All(static digit => digit is >= '0' and <= '9' or >= 'a' and <= 'f');
    }
}
