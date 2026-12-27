using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Style.Analyzers;

/// <summary>Recognizes a read of a task that has completed, which cannot block.</summary>
internal static class CompletedTaskProof
{
    /// <summary>Returns the task of <c>task.GetAwaiter()</c> and of <c>task.ConfigureAwait(false).GetAwaiter()</c>.</summary>
    /// <param name="awaiter">The awaiter that is read.</param>
    internal static IOperation? Awaited(IOperation? awaiter)
    {
        while (awaiter is IInvocationOperation { TargetMethod.Name: "GetAwaiter" or "ConfigureAwait", Instance: { } instance })
        {
            awaiter = instance;
        }

        return awaiter;
    }

    /// <summary>Returns whether a condition around the read has checked the task, or the task is the one that ContinueWith passes on.</summary>
    /// <param name="read">The operation that reads the result.</param>
    /// <param name="task">The task that is read, or <see langword="null"/> when it is not known.</param>
    internal static bool HasCompleted(IOperation read, IOperation? task)
    {
        if (task is null)
        {
            return false;
        }

        var antecedent = (task as IParameterReferenceOperation)?.Parameter.ContainingSymbol;
        var child = read;
        for (var parent = read.Parent; parent is not null; child = parent, parent = parent.Parent)
        {
            switch (parent)
            {
                case IConditionalOperation conditional when ReferenceEquals(child, conditional.WhenTrue) && Proves(conditional.Condition, task):
                case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } both when ReferenceEquals(child, both.RightOperand) && Proves(both.LeftOperand, task):
                    return true;
                case IAnonymousFunctionOperation function:
                    return SymbolEqualityComparer.Default.Equals(function.Symbol, antecedent)
                        && function.Parent is IDelegateCreationOperation { Parent: IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "ContinueWith" } } };
                case ILocalFunctionOperation:
                    return false;
                default:
                    break;
            }
        }

        return false;
    }

    private static bool Proves(IOperation condition, IOperation task)
    {
        while (condition is IParenthesizedOperation or IConversionOperation)
        {
            condition = condition is IParenthesizedOperation parenthesized ? parenthesized.Operand : ((IConversionOperation)condition).Operand;
        }

        var checkedTask = condition switch
        {
            IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } both => Proves(both.LeftOperand, task) || Proves(both.RightOperand, task) ? task : null,
            IPropertyReferenceOperation { Property.Name: "IsCompleted" or "IsCompletedSuccessfully" } property => property.Instance,
            IInvocationOperation { TargetMethod.Name: "Wait" } wait => wait.Instance,
            _ => null,
        };
        return checkedTask is not null && checkedTask.Syntax.IsEquivalentTo(task.Syntax);
    }
}
