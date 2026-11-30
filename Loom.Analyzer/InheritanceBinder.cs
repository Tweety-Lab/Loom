using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Analyzer.Analyzers;
using Loom.Analyzer.Symbols;
using Loom.Common.Diagnostics;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer;

internal static class InheritanceBinder
{
    private static readonly DiagnosticDescription InvalidBase = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Type '{0}' cannot inherit from '{1}'.");
    private static readonly DiagnosticDescription DuplicateInterface = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Interface '{0}' is listed more than once on type '{1}'.");
    private static readonly DiagnosticDescription BaseClassOrder = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Base class '{0}' must be declared before interfaces on type '{1}'.");
    private static readonly DiagnosticDescription CircularInheritance = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Inheritance cycle involving type '{0}'.");

    public static void Bind(AnalysisContext context, IEnumerable<ProgramNode> roots)
    {
        var declarations = roots.SelectMany(root => root.Descendants).Where(node => node is IInheritableNode).ToArray();

        foreach (var declaration in declarations)
        {
            var symbol = context.GetSymbol(declaration).Symbol;
            if (symbol is ExtensionSymbol extension && declaration is ExtensionDeclarationNode extensionNode)
            {
                BindExtension(context, extension, extensionNode);
                continue;
            }

            if (symbol is not TypeSymbol owner)
                continue;

            var interfaces = new List<TypeSymbol>();
            var inheritance = ((IInheritableNode)declaration).Inheritance;
            owner.BaseType = null;

            foreach (var syntax in inheritance)
            {
                if (Resolve(context, syntax) is not { } type)
                    continue;

                if (owner.IsStatic || type.IsStatic || syntax.Modifiers.Count != 0 || syntax.ArraySize != null)
                    context.DiagnosticContext?.Report(InvalidBase, syntax.Span.StartToken?.Location, owner.Name, type.FullyQualifiedName);
                else if (type.KnownType == TypeSymbol.DefaultType.Interface)
                {
                    if (interfaces.Contains(type))
                        context.DiagnosticContext?.Report(DuplicateInterface, syntax.Span.StartToken?.Location, type.FullyQualifiedName, owner.Name);
                    else
                        interfaces.Add(type);
                }
                else if (owner.KnownType == TypeSymbol.DefaultType.Class && type.KnownType == TypeSymbol.DefaultType.Class && owner.BaseType == null)
                {
                    owner.BaseType = type;
                    if (syntax != inheritance[0])
                        context.DiagnosticContext?.Report(BaseClassOrder, syntax.Span.StartToken?.Location, type.FullyQualifiedName, owner.Name);
                }
                else
                    context.DiagnosticContext?.Report(InvalidBase, syntax.Span.StartToken?.Location, owner.Name, type.FullyQualifiedName);
            }

            owner.Interfaces = interfaces.ToArray();
        }

        foreach (var declaration in declarations)
        {
            if (context.GetSymbol(declaration).Symbol is TypeSymbol owner && HasCycle(owner, owner, []))
                context.DiagnosticContext?.Report(CircularInheritance, declaration.Span.StartToken?.Location, owner.Name);
        }
    }

    private static void BindExtension(AnalysisContext context, ExtensionSymbol extension, ExtensionDeclarationNode declaration)
    {
        var definition = TypeResolver.Resolve(context, declaration, declaration.TypeName.BaseName, extension.Arity);
        if (definition == null)
        {
            if (TypeResolver.Resolve(context, declaration, declaration.TypeName.BaseName) == null)
                context.DiagnosticContext?.Report(UnresolvedTypeAnalyzer.UnresolvedType, declaration.TypeName.Token.Location, declaration.TypeName.BaseName);

            extension.BaseType = null;
            extension.Interfaces = [];
            return;
        }

        var arguments = declaration.TypeParameters.Select(parameter => context.GetSymbol(parameter).Symbol as TypeSymbol).ToArray();
        extension.BaseType = arguments.Length == 0 || arguments.Any(argument => argument == null) ? definition : definition.Construct([.. arguments!]);
        context.Bind(declaration.TypeName, extension.BaseType);

        var interfaces = new List<TypeSymbol>();
        foreach (var syntax in declaration.Inheritance)
        {
            if (Resolve(context, syntax) is not { } type)
                continue;

            if (type.KnownType != TypeSymbol.DefaultType.Interface || type.IsStatic || syntax.Modifiers.Count != 0 || syntax.ArraySize != null)
                context.DiagnosticContext?.Report(InvalidBase, syntax.Span.StartToken?.Location, extension.Name, type.FullyQualifiedName);
            else if (interfaces.Contains(type))
                context.DiagnosticContext?.Report(DuplicateInterface, syntax.Span.StartToken?.Location, type.FullyQualifiedName, extension.Name);
            else
                interfaces.Add(type);
        }

        extension.Interfaces = interfaces;
    }

    private static TypeSymbol? Resolve(AnalysisContext context, TypeNode syntax)
    {
        var arguments = syntax.TypeArguments?.Select(argument => Resolve(context, argument)).ToArray() ?? [];
        var definition = TypeResolver.Resolve(context, syntax, syntax.Base.Text, arguments.Length);
        if (definition == null)
        {
            if (TypeResolver.Resolve(context, syntax, syntax.Base.Text) == null)
                context.DiagnosticContext?.Report(UnresolvedTypeAnalyzer.UnresolvedType, syntax.Base.Location, syntax.Base.Text);
            return null;
        }

        if (arguments.Any(argument => argument == null))
            return null;

        var resolved = arguments.Length == 0 ? definition : definition.Construct([.. arguments!]);
        if (syntax.ArraySize?.Size is { Text: var sizeText } && int.TryParse(sizeText, out var size))
            resolved = new ArrayTypeSymbol(resolved, size);

        context.Bind(syntax, resolved);
        return resolved;
    }

    private static bool HasCycle(TypeSymbol owner, TypeSymbol current, HashSet<TypeSymbol> visited)
    {
        current = current.OriginalDefinition;
        if (!visited.Add(current))
            return false;

        IEnumerable<TypeSymbol> bases = current.Interfaces;
        if (current.BaseType is { } baseType)
            bases = bases.Prepend(baseType);

        return bases.Any(type => ReferenceEquals(type.OriginalDefinition, owner) || HasCycle(owner, type, visited));
    }
}
