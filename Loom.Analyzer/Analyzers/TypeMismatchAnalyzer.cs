using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Analyzer.Symbols;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Checks for type mismatches.
/// </summary>
[LoomAnalyzer]
public class TypeMismatchAnalyzer : Analyzer
{
    public static DiagnosticDescription TypeMismatch = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Cannot implicitly cast '{0}' to expected type '{1}'.");
    public static DiagnosticDescription InvalidCast = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Cannot cast '{0}' to '{1}'.");
    public static DiagnosticDescription UnexpectedValue = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Cannot return a value from a method that returns void.");
    public static DiagnosticDescription MissingReturn = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Method with return type '{0}' must return a value.");

    [Visitor]
    public void Visit(ReturnStatementNode node)
    {
        var declaration = Context.GetParent(node);

        while (declaration != null && Context.GetSymbol(declaration).Symbol is not MethodSymbol)
            declaration = Context.GetParent(declaration);

        if (declaration == null || Context.GetSymbol(declaration).Symbol is not MethodSymbol methodSymbol)
            return;

        var returnType = methodSymbol.ReturnType;

        if (returnType == null)
            return;

        var isVoid = returnType.KnownType == TypeSymbol.DefaultType.Void;

        // return; when return is not void
        if (node.Expression == null)
        {
            if (!isVoid)
                Context.DiagnosticContext?.Report(MissingReturn, node.Span.StartToken?.Location, returnType.Name);

            return;
        }

        // return value; when return is void
        if (isVoid)
        {
            Context.DiagnosticContext?.Report(UnexpectedValue, node.Span.StartToken?.Location);
            return;
        }

        Check(returnType, node.Expression);
    }

    [Visitor]
    public void Visit(LocalDeclarationStatementNode node)
    {
        var localSymbol = Context.GetSymbol(node).Symbol as LocalVariableSymbol;
        if (localSymbol == null || localSymbol.Type == null)
            return;

        var initializer = node.Variable.Initializer;

        Check(localSymbol.Type, initializer);
    }

    [Visitor]
    public void Visit(FieldDeclarationNode node)
    {
        var fieldSymbol = Context.GetSymbol(node).Symbol as FieldSymbol;
        if (fieldSymbol == null || fieldSymbol.Type == null)
            return;

        var initializer = node.Variable.Initializer;

        Check(fieldSymbol.Type, initializer);
    }

    [Visitor]
    public void Visit(PropertyDeclarationNode node)
    {
        if (node.Initializer != null && Context.GetSymbol(node).Symbol is PropertySymbol { Type: { } type })
            Check(type, node.Initializer);
    }

    [Visitor]
    public void Visit(AssignmentStatementNode node)
    {
        if (Context.ExpressionTypes.TryGetValue(node.Target, out var targetType))
            Check(targetType, node.Value);
    }

    [Visitor]
    public void Visit(CastExpressionNode node)
    {
        if (!Context.ExpressionTypes.TryGetValue(node.Expression, out var sourceType) || !Context.ExpressionTypes.TryGetValue(node, out var targetType))
            return;

        if (!TypeConversions.CanExplicitlyConvert(sourceType, targetType))
            Context.DiagnosticContext?.Report(InvalidCast, node.Span.StartToken?.Location, sourceType.Name, targetType.Name);
    }

    [Visitor]
    public void Visit(InstanceCreationExpresssionNode node) => CheckArguments(Context.GetSymbol(node).As<MethodSymbol>()?.Parameters, node.Arguments);

    [Visitor]
    public void Visit(CallExpressionNode node) => CheckArguments(Context.GetSymbol(node).As<MethodSymbol>()?.Parameters, node.Arguments);

    [Visitor]
    public void Visit(ArrayLiteralNode node)
    {
        if (Context.ExpressionTypes.TryGetValue(node, out var type) && type is ArrayTypeSymbol array)
            foreach (var element in node.Elements)
                Check(array.ElementType, element);
    }

    private void CheckArguments(IEnumerable<ParameterSymbol>? parameters, IReadOnlyList<ExpressionNode> arguments)
    {
        if (parameters == null)
            return;

        var expected = parameters.ToArray();

        for (int index = 0; index < arguments.Count; index++)
        {
            // Extra arguments are reported separately, and missing ones are reported by the binding stage
            if (index >= expected.Length || expected[index].Type == null)
                continue;

            Check(expected[index].Type!, arguments[index]);
        }
    }

    private void Check(TypeSymbol assignee, ExpressionNode assigned)
    {
        if (!Context.ExpressionTypes.TryGetValue(assigned, out var assignedType))
            return;

        if (!TypeConversions.CanImplicitlyConvert(assignedType, assignee))
            Context.DiagnosticContext?.Report(TypeMismatch, assigned.Span.StartToken?.Location, assignedType.Name, assignee.Name);
    }
}
