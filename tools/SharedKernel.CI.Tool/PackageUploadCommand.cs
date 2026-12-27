using System.CommandLine;
using SharedKernel.CI.Forgejo;
using SharedKernel.Forge;
using SharedKernel.Forgejo;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    /// <summary>Creates the command that uploads one file as a generic package of a Forgejo instance.</summary>
    private static class PackageUploadCommand
    {
        private const string NameForm = "letters, digits, '.', '-', '+' and '_', and more than dots";

        public static Command Create(string workingDirectory, CiToolServices services)
        {
            var forgeOption = new ForgeOption("Address of the Forgejo instance, such as https://codeberg.org, that receives the file. Its token comes from FORGEJO_TOKEN, never from an argument.", ForgeKind.Forgejo)
            {
                Required = true,
            };
            var ownerOption = JobImageCommands.Checked("--owner", "name", "User or organization that owns the package.", NameForm, ForgejoPackageFile.IsName);
            var packageOption = JobImageCommands.Checked("--package", "name", "Name of the generic package.", NameForm, ForgejoPackageFile.IsName);
            var versionOption = JobImageCommands.Checked(
                "--package-version", "version", "Version of the package that receives the file. A file of a version is never replaced.", NameForm, ForgejoPackageFile.IsName);
            var fileOption = ImageInputsCommands.Required("--file", "File to upload under its own name. Relative to the current directory.", "file");
            var sha256Option = JobImageCommands.Checked(
                "--sha256", "hex", "SHA-256 that the file must have, as pack-image-inputs printed it.", "64 lowercase hexadecimal digits", ImageInputsCommands.IsSha256);
            var command = new Command(
                "upload-generic-package",
                "Upload one file as a generic package of a Forgejo instance, then download it without credentials, require the same SHA-256, and print the address to pin.")
            {
                forgeOption,
                ownerOption,
                packageOption,
                versionOption,
                fileOption,
                sha256Option,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, _) =>
                {
                    var owner = parseResult.GetRequiredValue(ownerOption);
                    var token = ForgejoToken.Find(services.GetEnvironmentVariable)
                        ?? throw new InvalidOperationException($"Set FORGEJO_TOKEN to a token that may write the packages of {owner}; no request was sent.");
                    var download = new AnonymousDownload(services.CreateDownloadHandler, CiToolServices.UserAgent)
                    {
                        Limits = services.DownloadLimits,
                        TimeProvider = services.DownloadTimeProvider,
                    };
                    await new ForgejoGenericPackages(services.CreateApiHandler, download, CiToolServices.UserAgent) { TimeProvider = services.DownloadTimeProvider }.Upload(
                        new ForgejoPackageFile(
                            parseResult.GetRequiredValue(forgeOption).Server,
                            owner,
                            parseResult.GetRequiredValue(packageOption),
                            parseResult.GetRequiredValue(versionOption),
                            Path.GetFullPath(parseResult.GetRequiredValue(fileOption), workingDirectory),
                            parseResult.GetRequiredValue(sha256Option)),
                        token,
                        output,
                        ct).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false));
            return command;
        }
    }
}
