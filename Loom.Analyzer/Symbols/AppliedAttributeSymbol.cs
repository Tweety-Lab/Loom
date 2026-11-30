using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Symbols;

public sealed class AppliedAttributeSymbol(TypeSymbol attribute, AttributeApplicationNode application) : Symbol(application.Name.Text)
{
    /// <summary> The resolved attribute declaration. </summary>
    public TypeSymbol Attribute { get; } = attribute;

    /// <summary> The attribute constructor selected by this application. </summary>
    public MethodSymbol? Constructor => Attribute.Members.OfType<MethodSymbol>().FirstOrDefault(method => method.Kind == MethodSymbol.MethodKind.Constructor);

    /// <summary> The source application. </summary>
    public AttributeApplicationNode Application { get; } = application;

    /// <summary> The attribute applications arguments. </summary>
    public IReadOnlyList<LiteralExpressionNode?> Arguments { get; internal set; } = [];
}