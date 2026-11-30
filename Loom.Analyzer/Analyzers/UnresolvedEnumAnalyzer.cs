using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Common.Diagnostics;
using Loom.Analyzer.Symbols;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Checks enum member references that do not exist.
/// </summary>
[LoomAnalyzer]
public sealed class UnresolvedEnumAnalyzer : Analyzer
{
    public static DiagnosticDescription UnresolvedEnumMember = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Enum '{0}' does not contain a member named '{1}'.");

    [Visitor]
    public void Visit(MemberAccessExpressionNode node)
    {
        if (node.Receiver is IdentifierNameNode typeName)
        {
            var typeInfo = Context.GetSymbol(typeName);
            if (typeInfo.Candidates.Count == 0)
                return;
        }

        if (Context.GetSymbol(node.Receiver).Symbol is not TypeSymbol { KnownType: TypeSymbol.DefaultType.Enum } enumType)
            return;

        if (Context.GetSymbol(node).Candidates.Count == 0)
            Context.DiagnosticContext?.Report(UnresolvedEnumMember, node.Name.Token.Location, enumType.Name, node.Name.BaseName);
    }
}