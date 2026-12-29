using System.Globalization;
using static SharedKernel.Packages.SetupRules;

namespace SharedKernel.Packages;

/// <summary>Validates the <c>setup</c> section. Each message starts with the JSON path of the problem.</summary>
internal static class SetupCommandParser
{
    private const int MaxCommands = 32;
    private const int MaxArguments = 64;
    private const int MaxArgumentLength = 4096;
    private const int MaxProgramLength = 1024;
    private const int MaxOutputLength = 256;

    /// <summary>Returns the validated commands in their declared order.</summary>
    /// <exception cref="InvalidOperationException">A value is invalid or repeated.</exception>
    public static IReadOnlyList<SetupCommand> Parse(PackageSetupDocument? document)
    {
        const string section = "$.setup.commands";
        Require(document?.Commands is null or { Length: <= MaxCommands }, section, "must hold at most 32 commands.");
        return Each(section, document?.Commands, Check, static command => command.Name);
    }

    private static void Check(string path, SetupCommand command)
    {
        RequireIdentifier($"{path}.name", command.Name);
        Require(command.Phase is SetupCommand.BeforePackages or SetupCommand.AfterPackages, $"{path}.phase", "must be \"beforePackages\" or \"afterPackages\".");
        CheckProgram($"{path}.unless", command.Unless.Program, command.Unless.Arguments);
        CheckProgram($"{path}.run", command.Run.Program, command.Run.Arguments);
        Require(command.Unless.HasOutput is not false, $"{path}.unless.hasOutput", "must be true when it is present.");
        Require(
            command.Unless.OutputStartsWith is null || (ValidText(command.Unless.OutputStartsWith, MaxOutputLength) && command.Unless.OutputStartsWith.Length > 0),
            $"{path}.unless.outputStartsWith", "must hold 1 to 256 characters without control characters.");
        Require(command.Unless is not { HasOutput: not null, OutputStartsWith: not null }, $"{path}.unless", "must not hold both outputStartsWith and hasOutput.");
    }

    private static void CheckProgram(string path, string program, string[]? arguments)
    {
        Require(
            ValidText(program, MaxProgramLength) && ValidProgram(program), $"{path}.program",
            "must be an absolute path or one that starts with ~/, of at most 1024 characters, without control characters and without empty, '.', or '..' segments.");
        Require(arguments is null or { Length: <= MaxArguments }, $"{path}.arguments", "must hold at most 64 arguments.");
        for (var index = 0; index < (arguments?.Length ?? 0); index++)
        {
            // WHY: RespectNullableAnnotations does not cover array elements.
            Require(
                arguments![index] is { } argument && ValidText(argument, MaxArgumentLength),
                string.Create(CultureInfo.InvariantCulture, $"{path}.arguments[{index}]"), "must be a text of at most 4096 characters without control characters.");
        }
    }

    private static bool ValidText(string value, int limit) => value.Length <= limit && !value.Any(char.IsControl);

    private static bool ValidProgram(string program)
    {
        var start = program.StartsWith("~/", StringComparison.Ordinal) ? 2 : 1;
        return (start == 2 || program.StartsWith('/', StringComparison.Ordinal)) && program[start..].Split('/').All(static segment => segment is not ("" or "." or ".."));
    }
}
