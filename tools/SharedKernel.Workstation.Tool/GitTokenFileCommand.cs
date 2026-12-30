using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.GitHubApp;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>
/// The <c>workstation git-token-file</c> command, a <see href="https://git-scm.com/docs/gitcredentials#_custom_helpers">credential helper of
/// Git</see> that answers for one user of one address with the token of a file. It writes nothing, asks no one, and opens no terminal.
/// </summary>
internal static class GitTokenFileCommand
{
    private const string Name = "git-token-file";

    /// <summary>Creates the command.</summary>
    /// <param name="host">The host.</param>
    public static Command Create(ToolHost host)
    {
        Option<string> address = new("--address") { Description = "The https address that the token is for, such as https://forge.example.com.", Required = true };
        Option<string> userName = new("--username") { Description = "The user name that the token belongs to.", Required = true };
        Option<string> file = new("--file") { Description = "The absolute path of the file that holds the token. Only your account may have access.", Required = true };
        Argument<string> operation = new("operation") { Description = "The operation that Git names. Only get is answered; any other one does nothing." };
        Command command = new(Name, "Answer Git as a credential helper with the token of a file, for one user of one address.") { address, userName, file, operation };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (_, _) =>
        {
            // WHY: Git requires a helper to ignore an operation that it does not know. The file belongs to whoever delivers the token,
            // so a store or an erase of Git leaves it alone.
            if (parseResult.GetValue(operation) != "get")
            {
                return ToolExitCodes.Success;
            }

            var authority = Authority(parseResult.GetRequiredValue(address));
            var user = UserName(parseResult.GetRequiredValue(userName));
            var path = AbsolutePath(parseResult.GetRequiredValue(file));
            using var request = await GitCredentialExchange.Read(host, Name, cancellationToken).ConfigureAwait(false);
            if (request.Protocol == Uri.UriSchemeHttps
                && string.Equals(request.Host, authority, StringComparison.OrdinalIgnoreCase)
                && (request.UserName is null || request.UserName == user))
            {
                await Answer(host.OpenOutput(), user, path, cancellationToken).ConfigureAwait(false);
            }

            return ToolExitCodes.Success;
        }).ConfigureAwait(false));
        return command;
    }

    private static async Task Answer(Stream output, string userName, string path, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).LinkTarget is not null)
        {
            throw new InvalidOperationException($"The token file '{path}' is a link. Name the file itself.");
        }

        var token = Encoding.UTF8.GetBytes(TokenFile.Read(path));
        try
        {
            await GitCredentialExchange.Answer(output, userName, token, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(token);
        }
    }

    private static string Authority(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && uri.PathAndQuery == "/"
        && uri.Fragment.Length == 0
            ? uri.Authority
            : throw new InvalidOperationException("--address must be an https address without a user, a path, or a query.");

    private static string UserName(string value) =>
        value.Length > 0 && !value.Any(char.IsControl)
            ? value
            : throw new InvalidOperationException("--username must not be empty or have a control character.");

    // WHY: Git runs a helper in the directory of the repository, so a relative path would let a repository supply the file.
    private static string AbsolutePath(string value) =>
        Path.IsPathFullyQualified(value)
            ? value
            : throw new InvalidOperationException("--file must be an absolute path.");
}
