namespace Loom.Analyzer.Symbols;

public sealed class AttributeSymbol(string name) : Symbol(name)
{
    /// <summary> Parameters accepted by this attribute declaration. </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; internal set; } = [];
}