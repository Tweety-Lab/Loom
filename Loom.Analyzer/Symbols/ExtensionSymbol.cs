
namespace Loom.Analyzer.Symbols;

public class ExtensionSymbol : Symbol, IExportableSymbol, IGenericSymbol
{
    /// <summary> The members declared by this extension. </summary>
    public virtual IReadOnlyList<Symbol> Members { get; internal set; } = [];

    /// <summary> The type this extension is extending. </summary>
    public virtual TypeSymbol? BaseType { get; internal set; }

    /// <summary> All interfaces declared directly on this extension. </summary>
    public virtual IReadOnlyList<TypeSymbol> Interfaces { get; internal set; } = [];

    /// <inheritdoc/>
    public virtual IReadOnlyList<TypeParameterSymbol> TypeParameters { get; internal set; } = [];

    /// <inheritdoc/>
    public virtual IReadOnlyList<TypeSymbol> TypeArguments => TypeParameters;

    /// <inheritdoc/>
    public int Arity => TypeParameters.Count;

    /// <inheritdoc/>
    public bool IsGeneric => Arity > 0;

    /// <inheritdoc/>
    public virtual bool ContainsTypeParameters => TypeArguments.Any(argument => argument.ContainsTypeParameters);

    /// <inheritdoc/>
    public bool IsExported { get; internal set; }

    /// <summary> Initializes an extension declaration. </summary>
    public ExtensionSymbol(string name) : base(name) { }
    
    /// <summary> Gets a declaration as a member of this type. </summary>
    public virtual Symbol GetMember(Symbol definition) => definition is MemberSymbol member && ReferenceEquals(member.ContainingType?.OriginalDefinition, OriginalDefinition) ? definition.OriginalDefinition : throw new ArgumentException($"'{definition.Name}' does not belong to '{Name}'.", nameof(definition));
}
