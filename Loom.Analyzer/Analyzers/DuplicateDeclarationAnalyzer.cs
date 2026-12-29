using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Analyzer.Symbols;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

[LoomAnalyzer]
public sealed class DuplicateDeclarationAnalyzer : Analyzer
{
    public static DiagnosticDescription DuplicateDeclaration = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "The name '{0}' is already declared in this scope.");

    [Visitor]
    public void Visit(LocalDeclarationStatementNode node)
    {
        if (Context.GetSymbol(node).Symbol is LocalVariableSymbol symbol)
            CheckDuplicate(node, symbol);
    }

    [Visitor]
    public void Visit(ParameterNode node)
    {
        if (Context.GetSymbol(node).Symbol is ParameterSymbol symbol)
            CheckDuplicate(node, symbol);
    }

    [Visitor]
    public void Visit(TypeParameterNode node)
    {
        if (Context.GetSymbol(node).Symbol is TypeParameterSymbol symbol)
            CheckDuplicate(node, symbol);
    }

    private void CheckDuplicate(ASTNode node, Symbol symbol)
    {
        if (Context.GetBinder(node) is not { } binder)
            return;

        foreach (var existing in binder.Symbols)
        {
            if (ReferenceEquals(existing, symbol))
                return;

            if (existing.Name == symbol.Name)
            {
                Context.DiagnosticContext?.Report(DuplicateDeclaration, node.Span.StartToken?.Location, symbol.Name);
                return;
            }
        }
    }
}
