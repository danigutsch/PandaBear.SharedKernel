using System.CommandLine;
using System.CommandLine.Parsing;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>
/// Requires <c>--</c> before the program of <c>run</c>. Without it the parser gives options that the caller meant for the program to this tool: its
/// <c>-h</c> prints the help of this tool with exit code 0, and its <c>--root</c> changes which file is decrypted.
/// </summary>
internal static class ProgramSeparator
{
    /// <summary>Reports whether a word of the program stands before <c>--</c>.</summary>
    public static bool IsMissing(ParseResult parseResult, Argument<string[]> program)
    {
        var words = parseResult.GetResult(program)?.Tokens.Count ?? 0;
        var separated = parseResult.Tokens.SkipWhile(static token => token.Type != TokenType.DoubleDash).Skip(1).Count();
        return words > separated;
    }

    /// <summary>Writes the refusal and returns the exit code of a wrong command line.</summary>
    public static int Refuse(ParseResult parseResult)
    {
        parseResult.InvocationConfiguration.Error.WriteLine("Put -- before the program: run [options] -- /path/to/program [arguments]. Nothing was read, decrypted or started.");
        return ToolExitCodes.Failed;
    }
}
