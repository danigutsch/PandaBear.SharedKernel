using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation guest-vm connect</c> command.</summary>
internal static class GuestConnectCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "connect";

    /// <summary>Creates the command.</summary>
    /// <param name="host">The host.</param>
    public static Command Create(ToolHost host)
    {
        Argument<string> device = new("device") { Description = "The network device that the connection is bound to." };
        Argument<string> address = new("address") { Description = "The IPv4 address of the guest. A name is refused." };
        Argument<string> port = new("port") { Description = "The port." };
        Command command = new(Name, "Relay standard input and output to a guest through one network device only, whatever the routes say. For ProxyCommand of SSH.")
        {
            device, address, port,
        };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (_, error) =>
        {
            WorkstationCommandLine.RequirePlatform(host.Workstation.IsLinux, "Linux");
            var connection = GuestConnection.Parse(parseResult.GetValue(device), parseResult.GetValue(address), parseResult.GetValue(port))
                ?? throw new InvalidOperationException("connect takes the name of a network device, an IPv4 address such as 172.30.5.10, and a port from 1 to 65535.");
            var input = host.OpenInput() ?? throw new InvalidOperationException("connect relays standard input, which is a terminal here. Name it in ProxyCommand of SSH.");
            var output = host.OpenOutput();
            await using (input.ConfigureAwait(false))
            await using (output.ConfigureAwait(false))
            {
                try
                {
                    await connection.Relay(input, output, cancellationToken).ConfigureAwait(false);
                    return ToolExitCodes.Success;
                }
                catch (IOException exception)
                {
                    await WorkstationCommandLine.WriteLines(error, exception.Message).ConfigureAwait(false);
                    return ToolExitCodes.Failed;
                }
            }
        }).ConfigureAwait(false));
        return command;
    }
}
