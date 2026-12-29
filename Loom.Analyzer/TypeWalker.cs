using Loom.Analyzer.Symbols;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;
using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace Loom.Analyzer;

/// <summary>
/// Walks the AST and resolves the <see cref="TypeSymbol"/> for every <see cref="ExpressionNode"/>.
/// </summary>
internal class TypeWalker : ASTWalker
{
    /// <summary> The owning <see cref="AnalysisContext"/>. </summary>
    public AnalysisContext Context { get; private set; }

    /// <summary> Initializes a new instance of the <see cref="TypeWalker"/> class. </summary>
    public TypeWalker(AnalysisContext context) => Context = context;

    /// <summary> Resolves the contextual type of <paramref name="node"/>, i.e. the type it is being initialized as. </summary>
    /// <remarks> This is what <c>default</c> literals resolve to. </remarks>
    public TypeSymbol? ResolveContextualType(ASTNode node)
    {
        var parent = Context.GetParent(node);

        if (parent is ArrayLiteralNode array)
        {
            var contextual = ResolveContextualType(array);

            return contextual is ArrayTypeSymbol arrayType ? arrayType.ElementType : TypeConversions.GetVectorElementType(contextual);
        }

        if (parent is PropertyDeclarationNode property)
            return Context.GetSymbol(property).As<PropertySymbol>()?.Type;

        if (parent is CastExpressionNode cast && node == cast.Expression)
            return TypeResolver.Resolve(Context, cast, cast.Type);

        if (parent is ReturnStatementNode && Context.FirstAncestorOrSelf<MethodDeclarationNode>(node) is { } method)
            return Context.GetSymbol(method).As<MethodSymbol>()?.ReturnType;

        if (parent is ReturnStatementNode && Context.FirstAncestorOrSelf<OperatorDeclarationNode>(node) is { } op)
            return Context.GetSymbol(op).As<MethodSymbol>()?.ReturnType;

        if (parent is ReturnStatementNode && Context.FirstAncestorOrSelf<AccessorNode>(node) is { } accessor)
            return Context.GetSymbol(accessor).As<MethodSymbol>()?.ReturnType;

        if (parent is ArrayAccessExpressionNode access && node == access.Index)
            return ResolveArgumentType(access.Index, [access.Receiver, access.Index], OverloadResolver.IndexOperatorCandidates(Context, access));

        if (parent is CallExpressionNode call && node is ExpressionNode argument && call.Arguments.Contains(argument))
        {
            var arguments = call.TypeArguments.Select(type => TypeResolver.Resolve(Context, call, type)).ToArray();
            var candidates = Context.GetSymbol(call.Callee).AsMembers().AsAll<MethodSymbol>().Where(method => method.Arity == arguments.Length);

            if (arguments.Any(type => type == null))
                return null;

            return ResolveArgumentType(argument, call.Arguments, candidates.Select(method => method.Arity == 0 ? method : method.Construct([.. arguments!])));
        }

        if (parent is InstanceCreationExpresssionNode creation && node is ExpressionNode constructorArgument
            && TypeResolver.Resolve(Context, creation, creation.TypeName.BaseName, creation.TypeArguments?.Count ?? 0) is { } containingType)
        {
            if (creation.TypeArguments is { Count: > 0 } typeArguments)
            {
                if (TypeResolver.Construct(Context, creation, containingType, typeArguments) is not { } constructed)
                    return null;

                containingType = constructed;
            }

            Context.Bind(creation.TypeName, containingType);
            return ResolveArgumentType(constructorArgument, creation.Arguments, OverloadResolver.ConstructorCandidates(containingType, creation));
        }

        var declaration = Context.FirstAncestorOrSelf<VariableDeclarationNode>(node);
        if (declaration != null)
            return TypeResolver.Resolve(Context, declaration, declaration.Type);

        var assignment = Context.FirstAncestorOrSelf<AssignmentStatementNode>(node);
        if (assignment != null && Context.ExpressionTypes.TryGetValue(assignment.Target, out var targetType))
            return targetType;

        return null;
    }

    private static TypeSymbol? ResolveArgumentType(ExpressionNode argument, IReadOnlyList<ExpressionNode> arguments, IEnumerable<MethodSymbol> candidates)
    {
        // Hacky
        int index = -1;
        for (int i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] == argument)
            {
                index = i;
                break;
            }
        }

        var types = candidates.Where(method => method.Parameters.Count == arguments.Count).Select(method => method.Parameters[index].Type).OfType<TypeSymbol>().ToArray();

        return types is [var first, ..] && types.All(type => TypeConversions.IsIdentical(first, type)) ? first : null;
    }

    [Visitor]
    public void Visit(NumberLiteralNode node) => Context.ExpressionTypes[node] = (TypeSymbol)Context.Binders.First().Value.Lookup("i32")!.First();

    [Visitor]
    public void Visit(DecimalLiteralNode node) => Context.ExpressionTypes[node] = (TypeSymbol)Context.Binders.First().Value.Lookup("f64")!.First();

    [Visitor]
    public void Visit(DefaultExpressionNode node)
    {
        var type = node.Type is { } declared ? TypeResolver.Resolve(Context, node, declared) ?? ResolveContextualType(node) : ResolveContextualType(node);
        Context.ExpressionTypes[node] = type ?? (TypeSymbol)Context.Binders.First().Value.Lookup("void")!.First();
    }

    [Visitor]
    public void Visit(SizeOfExpressionNode node)
    {
        TypeResolver.Resolve(Context, node, node.Type);
        Context.ExpressionTypes[node] = (TypeSymbol)Context.Binders.First().Value.Lookup("i64")!.First();
    }

    [Visitor]
    public void Visit(CastExpressionNode node)
    {
        if (TypeResolver.Resolve(Context, node, node.Type) is { } type)
            Context.ExpressionTypes[node] = type;
    }

    [Visitor]
    public void Visit(CharacterLiteralNode node) => Context.ExpressionTypes[node] = (TypeSymbol)Context.Binders.First().Value.Lookup("char")!.First();

    [Visitor]
    public void Visit(StringLiteralNode node)
    {
        if (TypeResolver.Resolve(Context, node, "Slice", 1) is not { } slice || TypeResolver.Resolve(Context, node, "char") is not { } charType)
            return;

        // String literal = Slice<char>
        Context.ExpressionTypes[node] = slice.Construct(charType);
    }

    [Visitor]
    public void Visit(RangeExpressionNode node)
    {
        if (TypeResolver.Resolve(Context, node, "Range", 1) is not { } range || TypeResolver.Resolve(Context, node, "i32") is not { } intType)
            return;

        // Range expression = Range<i32>
        Context.ExpressionTypes[node] = range.Construct(intType);

    }

    [Visitor]
    public void Visit(BooleanLiteralNode node) => Context.ExpressionTypes[node] = (TypeSymbol)Context.Binders.First().Value.Lookup("bool")!.First();

    [Visitor]
    public void Visit(IdentifierNameNode node)
    {
        if (node.Token.Type == Parser.Tokenizer.Token.TokenType.Self)
        {
            if (ResolveSelfType(node) is { } selfType)
            {
                Context.ExpressionTypes[node] = selfType;

                if (Context.GetSymbol(node).Symbol is ParameterSymbol self)
                    self.Type = selfType;
            }

            return;
        }

        var symbol = Context.GetSymbol(node).Symbol;

        if (symbol == null)
            return;

        var type = symbol switch
        {
            LocalVariableSymbol local => local.Type,
            MethodSymbol method => ResolveFuncType(node, method),
            FieldSymbol field => field.Type,
            PropertySymbol property => property.Type,
            ParameterSymbol parameter => parameter.Type,
            _ => null
        };

        if (type != null)
            Context.ExpressionTypes[node] = type;
    }

    [Visitor]
    public void Visit(MemberAccessExpressionNode node)
    {
        var receiverIsValue = Context.ExpressionTypes.TryGetValue(node.Receiver, out var receiverType);
        if (!receiverIsValue)
            receiverType = Context.GetSymbol(node.Receiver).Symbol as TypeSymbol;

        if (receiverType == null)
            return;

        var member = Context.GetSymbol(node).Candidates.FirstOrDefault();

        if (member is MethodSymbol method && ResolveFuncType(node, method) is { } function && (receiverIsValue || method.IsStatic))
            Context.ExpressionTypes[node] = function;

        else if (member is FieldSymbol field && field.Type is { } fieldType && (receiverIsValue || field.IsStatic))
            Context.ExpressionTypes[node] = fieldType;

        else if (member is PropertySymbol property && property.Type is { } propertyType && (receiverIsValue || property.IsStatic))
            Context.ExpressionTypes[node] = propertyType;
    }

    [Visitor]
    public void Visit(BinaryExpressionNode node)
    {
        if (node.Operator.Type != Parser.Tokenizer.Token.TokenType.Plus)
            return;

        var invocation = OverloadResolver.ResolveAdditionOperator(Context, node);
        Context.Bind(node, invocation);
        if (invocation.Symbol is MethodSymbol { ReturnType: { } returnType })
            Context.ExpressionTypes[node] = returnType;
        else if (invocation.Candidates.Count == 0 && Context.ExpressionTypes.TryGetValue(node.Left, out var left)
            && Context.ExpressionTypes.TryGetValue(node.Right, out var right)
            && IsNumericType(left.KnownType)
            && IsNumericType(right.KnownType))
            Context.ExpressionTypes[node] = SelectCommonNumericType(left, right);
    }

    private static bool IsIntegerType(TypeSymbol.DefaultType type) =>
        type is TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.I8 or TypeSymbol.DefaultType.I16 or TypeSymbol.DefaultType.I32 or TypeSymbol.DefaultType.I64 or TypeSymbol.DefaultType.I128
            or TypeSymbol.DefaultType.UI8 or TypeSymbol.DefaultType.UI16 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.UI128
            or TypeSymbol.DefaultType.IPtr or TypeSymbol.DefaultType.Char;

    private static bool IsUnsignedIntegerType(TypeSymbol.DefaultType type) =>
        type is TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.UI8 or TypeSymbol.DefaultType.UI16 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.UI128;

    private static bool IsFloatType(TypeSymbol.DefaultType type) => type is TypeSymbol.DefaultType.F32 or TypeSymbol.DefaultType.F64;

    private static bool IsNumericType(TypeSymbol.DefaultType type) => IsIntegerType(type) || IsFloatType(type);

    private static TypeSymbol SelectCommonNumericType(TypeSymbol left, TypeSymbol right)
    {
        if (IsFloatType(left.KnownType) || IsFloatType(right.KnownType))
        {
            if (left.KnownType == TypeSymbol.DefaultType.F64 || right.KnownType == TypeSymbol.DefaultType.F64)
                return left.KnownType == TypeSymbol.DefaultType.F64 ? left : right;

            return left.KnownType == TypeSymbol.DefaultType.F32 ? left : right;
        }

        return SelectCommonIntegerType(left, right);
    }

    private static int IntegerRank(TypeSymbol.DefaultType type) => type switch
    {
        TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.I8 or TypeSymbol.DefaultType.UI8 => 8,
        TypeSymbol.DefaultType.I16 or TypeSymbol.DefaultType.UI16 => 16,
        TypeSymbol.DefaultType.I32 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.Char => 32,
        TypeSymbol.DefaultType.I64 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.IPtr => 64,
        TypeSymbol.DefaultType.I128 or TypeSymbol.DefaultType.UI128 => 128,
        _ => 0
    };

    private static TypeSymbol SelectCommonIntegerType(TypeSymbol left, TypeSymbol right)
    {
        int leftRank = IntegerRank(left.KnownType);
        int rightRank = IntegerRank(right.KnownType);

        if (leftRank != rightRank)
            return leftRank > rightRank ? left : right;

        bool leftUnsigned = IsUnsignedIntegerType(left.KnownType);
        bool rightUnsigned = IsUnsignedIntegerType(right.KnownType);

        if (leftUnsigned != rightUnsigned)
            return leftUnsigned ? left : right;

        return left;
    }

    [Visitor]
    public void Visit(ArrayAccessExpressionNode node)
    {
        if (TryGetArrayType(node.Receiver, out var array))
        {
            Context.ExpressionTypes[node] = array.ElementType;
            return;
        }

        var invocation = OverloadResolver.ResolveIndexOperator(Context, node);
        Context.Bind(node, invocation);

        if (invocation.Symbol is MethodSymbol { ReturnType: { } returnType })
            Context.ExpressionTypes[node] = returnType;
    }

    [Visitor]
    public void Visit(IncrementExpressionNode node)
    {
        if (Context.ExpressionTypes.TryGetValue(node.Target, out var type))
            Context.ExpressionTypes[node] = type;
    }

    [Visitor]
    public void Visit(UnaryExpressionNode node)
    {
        if (Context.ExpressionTypes.TryGetValue(node.Operand, out var type) && IsNumericType(type.KnownType))
            Context.ExpressionTypes[node] = type;
    }

    [Visitor]
    public void Visit(ArrayLiteralNode node)
    {
        if (ResolveContextualType(node) is ArrayTypeSymbol contextual)
        {
            Context.ExpressionTypes[node] = contextual;
            return;
        }

        var elementType = node.Elements.Select(e => Context.ExpressionTypes.TryGetValue(e, out var type) ? type : null).FirstOrDefault(t => t != null) ?? TypeConversions.GetVectorElementType(ResolveContextualType(node));

        if (elementType == null)
            return;

        Context.ExpressionTypes[node] = new ArrayTypeSymbol(elementType, node.Elements.Count);
    }

    [Visitor]
    public void Visit(CallExpressionNode node)
    {
        // Type arguments are not children of the call, so they must be resolved against the call's scope explicitly
        foreach (var typeArgument in node.TypeArguments)
            TypeResolver.Resolve(Context, node, typeArgument);

        var invocation = OverloadResolver.Resolve(Context, node);
        Context.Bind(node, invocation);

        if (invocation.Symbol is MethodSymbol method && method.ReturnType is { } returnType)
            Context.ExpressionTypes[node] = returnType;
    }

    [Visitor]
    public void Visit(InstanceCreationExpresssionNode node)
    {
        var type = TypeResolver.Resolve(Context, node, node.TypeName.BaseName, node.TypeArguments?.Count ?? 0);
        if (type == null)
            return;

        if (type.KnownType != TypeSymbol.DefaultType.Struct && type.KnownType != TypeSymbol.DefaultType.Class)
        {
            Context.ExpressionTypes[node] = type;
            Context.Bind(node.TypeName, type);
            return;
        }

        if (node.TypeArguments is { Count: > 0 } typeArguments)
        {
            if (TypeResolver.Construct(Context, node, type, typeArguments) is not { } constructed)
                return;

            type = constructed;
        }

        Context.ExpressionTypes[node] = type;
        Context.Bind(node.TypeName, type);
        var constructors = OverloadResolver.ConstructorCandidates(type, node);

        Context.Bind(node, OverloadResolver.Resolve(Context, new CallExpressionNode(node.TypeName, new TypeArgumentListNode([]), node.Arguments), constructors));
    }

    private bool TryGetArrayType(ExpressionNode node, [NotNullWhen(true)] out ArrayTypeSymbol? array)
    {
        array = null;

        if (Context.ExpressionTypes.TryGetValue(node, out var type))
            array = type as ArrayTypeSymbol;

        // Bare field names are bound to their field which may not have a resolved type yet
        else if (node is IdentifierNameNode identifier)
            array = (Context.GetSymbol(identifier).Symbol switch
            {
                LocalVariableSymbol local => local.Type,
                FieldSymbol field => field.Type,
                PropertySymbol property => property.Type,
                ParameterSymbol parameter => parameter.Type,
                _ => null
            }) as ArrayTypeSymbol;

        return array != null;
    }

    private TypeSymbol? ResolveSelfType(ASTNode node)
    {
        MethodSymbol? method = Context.GetEnclosingMethod(node);

        if (method is null || method.IsStatic)
            return null;

        return method.ContainingType ?? method.ContainingExtension?.BaseType;
    }

    private TypeSymbol? ResolveFuncType(ASTNode context, MethodSymbol method)
    {
        if (TypeResolver.Resolve(Context, context, "Function", method.Parameters.Count + 1) is not { } funcType)
            return null;

        if (method.ReturnType == null)
            return null;

        IEnumerable<TypeSymbol?> paramTypes = method.Parameters.Select(p => p.Type);
        if (paramTypes.Any(t => t is null))
            return null;

        return funcType.Construct([method.ReturnType, .. paramTypes.Select(t => t!)]);
    }
}