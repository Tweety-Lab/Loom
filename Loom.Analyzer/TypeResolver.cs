using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Analyzer.Symbols;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer;

/// <summary>
/// Resolves type names within the current scope, falling back to types exported by imported modules.
/// </summary>
internal static class TypeResolver
{
    private static readonly DiagnosticDescription WrongArity = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Type '{0}' has no overload with {1} type argument(s).");

    /// <summary> Resolves a type by name in the scope of <paramref name="node"/>, or null if it could not be found. </summary>
    public static TypeSymbol? Resolve(AnalysisContext context, ASTNode node, string name, int? arity = null)
    {
        var candidates = LookupCandidates(context, node, name);
        if (arity is null)
            return candidates.FirstOrDefault(type => type.Arity == 0) ?? candidates.FirstOrDefault();

        if (candidates.FirstOrDefault(type => type.Arity == arity) is { } match)
            return match;

        if (candidates.Count > 0)
            context.DiagnosticContext?.Report(WrongArity, node.Span.StartToken?.Location, name, arity.Value);

        return null;
    }

    /// <summary> Resolves a declared type. </summary>
    public static TypeSymbol? Resolve(AnalysisContext context, ASTNode node, TypeNode type)
    {
        var typeArguments = type.TypeArguments?.ToArray() ?? [];
        var elementType = Resolve(context, node, type.Base.Text, typeArguments.Length);

        if (elementType == null)
            return null;

        if (typeArguments.Length > 0)
        {
            var arguments = typeArguments.Select(argument => Resolve(context, node, argument)).ToArray();
            if (arguments.Any(argument => argument == null))
                return null;

            elementType = elementType.Construct([.. arguments!]);
        }

        var resolved = type.ArraySize?.Size is { Text: var size } && int.TryParse(size, out var arraySize) ? new ArrayTypeSymbol(elementType, arraySize) : elementType;

        context.Bind(type, resolved);
        return resolved;
    }

    /// <summary> Resolves arguments in their use-site scope, then constructs the semantic type. </summary>
    internal static TypeSymbol? Construct(AnalysisContext context, ASTNode node, TypeSymbol definition, IReadOnlyList<TypeNode> typeArguments)
    {
        var arguments = typeArguments.Select(argument => Resolve(context, node, argument)).ToArray();
        if (definition.Arity != arguments.Length)
        {
            context.DiagnosticContext?.Report(WrongArity, node.Span.StartToken?.Location, definition.Name, arguments.Length);
            return null;
        }
        return arguments.Any(argument => argument == null) ? null : definition.Construct([.. arguments!]);
    }

    private static IReadOnlyList<TypeSymbol> LookupCandidates(AnalysisContext context, ASTNode node, string name)
    {
        var inScope = context.GetBinder(node)?.Lookup(name)?.OfType<TypeSymbol>().ToArray() ?? [];
        if (inScope.Length > 0)
            return inScope;

        var programNode = context.FirstAncestorOrSelf<ProgramNode>(node);
        if (programNode == null)
            return [];

        foreach (var import in programNode.Imports)
        {
            var moduleSymbol = context.GetSymbol(import.ModuleName).Symbol as ModuleSymbol;
            if (moduleSymbol?.DeclaringNode is not ModuleNode moduleNode || !context.Binders.TryGetValue(moduleNode, out var moduleBinder))
                continue;

            var imported = moduleBinder.Lookup(name)?.OfType<TypeSymbol>().ToArray() ?? [];
            if (imported.Length > 0)
                return imported;
        }

        return [];
    }
}