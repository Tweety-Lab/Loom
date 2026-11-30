using Loom.Analyzer.Symbols;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Analyzers;

/// <summary>
/// Applies linkage naming rules declared by <c>ExternInfo</c> attributes.
/// </summary>
[LoomAnalyzer]
public sealed class ExternInfoAnalyzer : Analyzer
{
    [Visitor]
    public void Visit(MethodDeclarationNode node)
    {
        if (Context.GetSymbol(node).Symbol is not MethodSymbol method)
            return;

        if (method.AppliedAttributes.Any(IsCExternAttribute))
            method.FullyQualifiedName = method.Name;
    }

    private bool IsCExternAttribute(AppliedAttributeSymbol applied) => applied.Attribute.FullyQualifiedName == "Standard::FFI::ExternInfo" && applied.Arguments.First()?.TryGetValue<int>() == 0;
}
