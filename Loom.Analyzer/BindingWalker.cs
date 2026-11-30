using Loom.Analyzer.Symbols;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.Analyzer;

/// <summary>
/// Walks the AST and binds <see cref="Symbol"/>s to <see cref="ASTNode"/>s, resolving declared types onto their symbols and binding identifier references to their symbols.
/// </summary>
internal class BindingWalker : ASTWalker
{
    /// <summary> The owning <see cref="AnalysisContext"/>. </summary>
    public AnalysisContext Context { get; private set; }

    /// <summary> Initializes a new instance of the <see cref="BindingWalker"/> class. </summary>
    public BindingWalker(AnalysisContext context) => Context = context;

    [Visitor]
    public void Visit(MethodDeclarationNode node)
    {
        if (Context.GetSymbol(node).Symbol is MethodSymbol symbol)
            symbol.ReturnType = TypeResolver.Resolve(Context, node, node.ReturnType);
    }

    [Visitor]
    public void Visit(AttributeApplicationNode node)
    {
        var candidates = Lookup(node, node.Name.Text).OfType<TypeSymbol>().Where(type => type.KnownType == TypeSymbol.DefaultType.Attribute).ToArray();
        if (candidates.Length == 1)
        {
            var applied = new AppliedAttributeSymbol(candidates[0], node);
            applied.Arguments = [.. node.Arguments.Select(GetConstantLiteral)];

            Context.Bind(node, applied);
            if (Context.FirstAncestorOrSelf<MethodDeclarationNode>(node) is { } methodNode && Context.GetSymbol(methodNode).Symbol is MethodSymbol method)
                method.AppliedAttributes = [.. method.AppliedAttributes, applied];
        }
        else
            Context.Bind(node, SymbolInfo.OfCandidates(candidates));
    }

    private LiteralExpressionNode? GetConstantLiteral(ExpressionNode expression) => expression is LiteralExpressionNode literal ? literal : Context.GetSymbol(expression).Symbol is FieldSymbol { ConstantValue: { } value } ? value : null;

    [Visitor]
    public void Visit(OperatorDeclarationNode node)
    {
        if (Context.GetSymbol(node).Symbol is MethodSymbol symbol)
            symbol.ReturnType = TypeResolver.Resolve(Context, node, node.ReturnType);
    }

    [Visitor]
    public void Visit(ParameterNode node)
    {
        if (Context.GetSymbol(node).Symbol is ParameterSymbol symbol)
            symbol.Type = TypeResolver.Resolve(Context, node, node.Type);
    }

    [Visitor]
    public void Visit(FieldDeclarationNode node)
    {
        if (Context.GetSymbol(node).Symbol is FieldSymbol symbol)
            symbol.Type = TypeResolver.Resolve(Context, node, node.Variable.Type);
    }

    [Visitor]
    public void Visit(LocalDeclarationStatementNode node)
    {
        if (Context.GetSymbol(node).Symbol is LocalVariableSymbol symbol)
            symbol.Type = TypeResolver.Resolve(Context, node, node.Variable.Type);
    }

    [Visitor]
    public void Visit(PropertyDeclarationNode node)
    {
        if (Context.GetSymbol(node).Symbol is not PropertySymbol symbol)
            return;

        symbol.Type = TypeResolver.Resolve(Context, node, node.Type);

        if (symbol.BackingField != null)
            symbol.BackingField.Type = symbol.Type;

        if (symbol.Getter != null)
            symbol.Getter.ReturnType = symbol.Type;

        if (symbol.Setter != null)
        {
            symbol.Setter.ReturnType = TypeResolver.Resolve(Context, node, "void");
            symbol.Setter.Parameters[0].Type = symbol.Type;
        }
    }

    [Visitor]
    public void Visit(IdentifierNameNode node) => Context.Bind(node, SymbolInfo.OfCandidates(Lookup(node)));

    private IEnumerable<Symbol> Lookup(IdentifierNameNode node)
    {
        // Search local scope
        if (Context.GetBinder(node)?.Lookup(node.BaseName) is { } local)
            return local;

        // Search imported modules
        var programNode = Context.FirstAncestorOrSelf<ProgramNode>(node);

        if (programNode == null)
            return [];

        foreach (var import in programNode.Imports)
        {
            var moduleSymbol = Context.GetSymbol(import.ModuleName).Symbol as ModuleSymbol;
            if (moduleSymbol?.DeclaringNode is not ModuleNode moduleNode)
                continue;

            // The first module that declares the name owns it
            if (Context.Binders[moduleNode].Lookup(node.BaseName) is { } imported)
                return imported.Where(s => s is not ModuleSymbol);
        }

        return [];
    }

    private IEnumerable<Symbol> Lookup(ASTNode node, string name)
    {
        if (Context.GetBinder(node)?.Lookup(name) is { } local)
            return local;

        var programNode = Context.FirstAncestorOrSelf<ProgramNode>(node);
        if (programNode == null)
            return [];

        foreach (var import in programNode.Imports)
        {
            var moduleSymbol = Context.GetSymbol(import.ModuleName).Symbol as ModuleSymbol;
            if (moduleSymbol?.DeclaringNode is not ModuleNode moduleNode)
                continue;

            if (Context.Binders[moduleNode].Lookup(name) is { } imported)
                return imported.Where(symbol => symbol is not ModuleSymbol);
        }

        return [];
    }
}