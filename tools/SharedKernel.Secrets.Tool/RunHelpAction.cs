using System.CommandLine;
using System.CommandLine.Invocation;

namespace SharedKernel.Secrets.Tool;

/// <summary>Prints the help, except for a run whose program is not after <c>--</c>.</summary>
/// <param name="help">The action that prints the help.</param>
/// <param name="run">The <c>run</c> command, whose only argument is the program with its arguments.</param>
internal sealed class RunHelpAction(SynchronousCommandLineAction help, Command run) : SynchronousCommandLineAction
{
    /// <inheritdoc />
    public override bool ClearsParseErrors => true;

    /// <inheritdoc />
    public override int Invoke(ParseResult parseResult) =>
        parseResult.CommandResult.Command == run && run.Arguments is [Argument<string[]> program] && ProgramSeparator.IsMissing(parseResult, program)
            ? ProgramSeparator.Refuse(parseResult)
            : help.Invoke(parseResult);
}
