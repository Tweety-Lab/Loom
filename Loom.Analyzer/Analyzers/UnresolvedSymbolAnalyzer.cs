using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Analyzer.Analyzers;

[LoomAnalyzer]
public sealed class UnresolvedSymbolAnalyzer : Analyzer
{
    public static DiagnosticDescription UnresolvedSymbol = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "The name '{0}' does not exist in the current scope.");

    [Visitor]
    public void Visit(IdentifierNameNode node)
    {
        if (IsNonReferenceOccurrence(node))
            return;

        if (Context.GetSymbol(node).Candidates.Count == 0)
            Context.DiagnosticContext?.Report(UnresolvedSymbol, node.Token.Location, node.BaseName);
    }

    private bool IsNonReferenceOccurrence(IdentifierNameNode node)
    {
        if (node.Token.Type == TokenType.Self)
            return true;

        return Context.GetParent(node) switch
        {
            MemberAccessExpressionNode member when ReferenceEquals(member.Name, node) => true,
            InstanceCreationExpresssionNode creation when ReferenceEquals(creation.ConstructorName, node) => true,
            ImportNode => true,
            _ => false
        };
    }
}
