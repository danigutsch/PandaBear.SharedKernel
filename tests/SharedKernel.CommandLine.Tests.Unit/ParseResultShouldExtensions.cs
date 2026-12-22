using System.CommandLine;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Assertions on the result of parsing arguments with the options under test.</summary>
internal static class ParseResultShouldExtensions
{
    /// <summary>Asserts that parsing reported no error and that <paramref name="option"/> holds <paramref name="expected"/>.</summary>
    /// <typeparam name="T">The type of the option value.</typeparam>
    /// <param name="result">The parse result.</param>
    /// <param name="option">The option that was parsed.</param>
    /// <param name="expected">The value the option holds.</param>
    public static void ShouldParseTo<T>(this ParseResult result, Option<T> option, T expected)
        where T : notnull
    {
        result.Errors.ShouldBeEmpty();
        result.GetValue(option).ShouldBe(expected);
    }

    /// <summary>Asserts that parsing reported exactly the error messages in <paramref name="messages"/>.</summary>
    /// <param name="result">The parse result.</param>
    /// <param name="messages">The expected error messages in order.</param>
    public static void ShouldFailWith(this ParseResult result, params string[] messages) =>
        CommandParsing.Errors(result).ShouldBe(messages);
}
