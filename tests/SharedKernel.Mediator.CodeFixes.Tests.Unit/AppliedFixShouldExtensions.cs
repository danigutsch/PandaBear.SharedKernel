namespace SharedKernel.Mediator.CodeFixes.Tests.Unit;

/// <summary>Assertions on the source a mediator code fix produced.</summary>
internal static class AppliedFixShouldExtensions
{
    /// <summary>Asserts that the request record declares the mediator request interface.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="record">The record name and parameter list.</param>
    /// <param name="requestInterface">The mediator interface, without namespace.</param>
    public static void ShouldDeclareRequest(this AppliedFix fix, string record, string requestInterface) =>
        fix.UpdatedText.ShouldContain($"public sealed record {record} : global::SharedKernel.Mediator.{requestInterface};", StringComparison.Ordinal);

    /// <summary>Asserts that a public <c>Handle</c> method forwards to the explicit interface implementation.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="responseType">The response type of the method.</param>
    /// <param name="requestType">The request type of the method.</param>
    /// <param name="handlerInterface">The mediator handler interface, without namespace.</param>
    public static void ShouldForwardToExplicitHandle(this AppliedFix fix, string responseType, string requestType, string handlerInterface)
    {
        fix.UpdatedText.ShouldContain($"public global::System.Threading.Tasks.ValueTask<{responseType}> Handle({requestType} request, global::System.Threading.CancellationToken ct)", StringComparison.Ordinal);
        fix.UpdatedText.ShouldContain($"return ((global::SharedKernel.Mediator.{handlerInterface})this).Handle(request, ct);", StringComparison.Ordinal);
    }

    /// <summary>Asserts that a handler class implementing the interface was generated in its own file.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="handlerName">The class and file name.</param>
    /// <param name="handlerInterface">The mediator handler interface, without namespace.</param>
    /// <param name="responseType">The response type of the <c>Handle</c> method.</param>
    public static void ShouldGenerateHandler(this AppliedFix fix, string handlerName, string handlerInterface, string responseType)
    {
        var source = fix.DocumentText($"{handlerName}.cs");
        source.ShouldContain($"public sealed class {handlerName} : global::SharedKernel.Mediator.{handlerInterface}", StringComparison.Ordinal);
        source.ShouldContain($"public global::System.Threading.Tasks.ValueTask<{responseType}> Handle(", StringComparison.Ordinal);
    }

    /// <summary>Asserts that the token parameter carries <c>[EnumeratorCancellation]</c>.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="parameterName">The name of the token parameter.</param>
    public static void ShouldAnnotateEnumeratorCancellation(this AppliedFix fix, string parameterName) =>
        fix.UpdatedText.ShouldContain($"[global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken {parameterName}", StringComparison.Ordinal);
}
