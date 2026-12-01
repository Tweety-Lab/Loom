using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Analyzer.Symbols;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Checks that the 'self' keyword is used within valid contexts.
/// </summary>
[LoomAnalyzer]
public class SelfAnalyzer : Analyzer
{
    public static DiagnosticDescription SelfOutsideInstanceMember = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "The 'self' keyword can only be used within an instance member.");
    public static DiagnosticDescription CannotAssignSelf = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Cannot assign to 'self'.");

    [Visitor]
    public void Visit(IdentifierNameNode node)
    {
        if (node.Token.Type != TokenType.Self)
            return;

        if (Context.GetEnclosingMethod(node) is not { IsStatic: false } method || (method.ContainingType == null && method.ContainingExtension == null))
            Context.DiagnosticContext?.Report(SelfOutsideInstanceMember, node.Token.Location);

        ASTNode? parent = Context.GetParent(node);

        if (parent is AssignmentStatementNode assignment && ReferenceEquals(assignment.Target, node) || parent is IncrementExpressionNode increment && ReferenceEquals(increment.Target, node))
            Context.DiagnosticContext?.Report(CannotAssignSelf, node.Token.Location);
    }
}