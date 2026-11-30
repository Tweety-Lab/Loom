using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Checks for usage of attributes that do not exist.
/// </summary>
[LoomAnalyzer]
public sealed class UnresolvedAttributeAnalyzer : Analyzer
{
    public static DiagnosticDescription UnresolvedAttribute = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "The attribute '{0}' could not be found.");

    [Visitor]
    public void Visit(AttributeApplicationNode node)
    {
        if (Context.GetSymbol(node).Candidates.Count == 0)
            Context.DiagnosticContext?.Report(UnresolvedAttribute, node.Name.Location, node.Name.Text);
    }
}