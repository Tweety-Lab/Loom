using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Common.Diagnostics;
using Loom.Analyzer.Symbols;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Checks where type parameters with special constraints are used.
/// </summary>
[LoomAnalyzer]
public sealed class TypeConstraintAnalyzer : Analyzer
{
    public static DiagnosticDescription AllowsVoidOnlyInReturnType = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Type parameter '{0}' allows void and can only be used as a method return type.");

    [Visitor]
    public void Visit(TypeNode node)
    {
        if (Context.GetSymbol(node).Symbol is not TypeParameterSymbol typeParameter || !AllowsVoid(typeParameter))
            return;

        if (Context.FirstAncestorOrSelf<MethodDeclarationNode>(node) is { } method && ReferenceEquals(node, method.ReturnType))
            return;

        Context.DiagnosticContext?.Report(AllowsVoidOnlyInReturnType, node.Base.Location, typeParameter.Name);
    }

    private static bool AllowsVoid(TypeParameterSymbol typeParameter) => (typeParameter.DeclaringNode as TypeParameterNode)?.Constraints?.Any(constraint => constraint.Allows && constraint.Type.Base.Text == "void") == true;
}