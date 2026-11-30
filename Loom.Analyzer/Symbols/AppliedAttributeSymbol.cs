using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer.Symbols;

public sealed class AppliedAttributeSymbol(AttributeSymbol attribute, AttributeApplicationNode application) : Symbol(application.Name.Text)
{
    /// <summary> The resolved attribute declaration. </summary>
    public AttributeSymbol Attribute { get; } = attribute;

    /// <summary> The source application. </summary>
    public AttributeApplicationNode Application { get; } = application;
}