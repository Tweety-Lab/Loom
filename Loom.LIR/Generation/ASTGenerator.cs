using Loom.Analyzer.Symbols;
using Loom.Common;
using Loom.LIR.Objects;
using Loom.Parser.AST;
using Loom.Parser.AST.Rules.Default;

namespace Loom.LIR.Generation;

/// <summary>
/// Converts an Abstract Syntax Tree (AST) into Loom Intermediate Representation (LIR).
/// </summary>
public class ASTGenerator
{
    private LIRCompilationUnit unit = null!;
    private CompilationContext context;

    /// <summary> Initializes a new instance of the <see cref="ASTGenerator"/> class. </summary>
    public ASTGenerator(CompilationContext context) => this.context = context;

    /// <summary> Generates Loom Intermediate Representation (LIR) from all Abstract Syntax Tree (AST) roots in the program. </summary>
    /// <param name="roots"> All roots of the AST. </param>
    /// <returns> The generated LIR unit. </returns>
    public LIRCompilationUnit Generate(IEnumerable<ProgramNode> roots)
    {
        // Eventually, we want to link units instead of compiling into just one

        var rootList = roots.ToList();
        unit = new LIRCompilationUnit(context.ProjectName ?? string.Join("+", rootList.Select(r => r.Name)));

        var contents = rootList.SelectMany(root => root.Modules).SelectMany(module => module.Body.Contents).ToList();

        TypeDeclarationGenerator typeGenerator = new(context, unit);
        MethodGenerator methodGenerator = new(context, unit);

        foreach (var content in contents)
        {
            if (content is ITypeDeclarationNode typeDeclaration)
                typeGenerator.DeclareTypeDeclaration(typeDeclaration);

            else if (content is MethodDeclarationNode method)
                methodGenerator.GenerateMethodDeclaration(method);

            else if (content is ExtensionDeclarationNode extension)
                foreach (var extensionMethod in extension.Body.Contents.OfType<MethodDeclarationNode>())
                    methodGenerator.GenerateMethodDeclaration(extensionMethod);
        }

        foreach (var content in contents)
        {
            if (content is ITypeDeclarationNode typeDeclaration)
                typeGenerator.GenerateTypeDeclarationBodies(typeDeclaration);

            else if (content is MethodDeclarationNode method)
                methodGenerator.GenerateMethodBody(method);

            else if (content is ExtensionDeclarationNode extension)
                foreach (var extensionMethod in extension.Body.Contents.OfType<MethodDeclarationNode>())
                    methodGenerator.GenerateMethodBody(extensionMethod);
        }

        return unit;
    }

    public static LIRType ConvertType(TypeSymbol type, TypeSubstitution? substitution = null)
    {
        if (substitution != null)
            type = substitution.Resolve(type);

        if (type is ArrayTypeSymbol array)
            return new LIRArrayType(ConvertStorageType(array.ElementType, substitution), array.Size);

        LIRType elementType = type.KnownType switch
        {
            TypeSymbol.DefaultType.Void => LIRType.Void,
            TypeSymbol.DefaultType.Bool => LIRType.Boolean,
            TypeSymbol.DefaultType.Byte => LIRType.Byte,
            TypeSymbol.DefaultType.I8 => LIRType.Int8,
            TypeSymbol.DefaultType.I16 => LIRType.Int16,
            TypeSymbol.DefaultType.I32 => LIRType.Int32,
            TypeSymbol.DefaultType.Enum => LIRType.Int32,
            TypeSymbol.DefaultType.I64 => LIRType.Int64,
            TypeSymbol.DefaultType.I128 => LIRType.Int128,
            TypeSymbol.DefaultType.UI8 => LIRType.UInt8,
            TypeSymbol.DefaultType.UI16 => LIRType.UInt16,
            TypeSymbol.DefaultType.UI32 => LIRType.UInt32,
            TypeSymbol.DefaultType.UI64 => LIRType.UInt64,
            TypeSymbol.DefaultType.UI128 => LIRType.UInt128,
            TypeSymbol.DefaultType.F32 => LIRType.Float32,
            TypeSymbol.DefaultType.F64 => LIRType.Float64,
            TypeSymbol.DefaultType.Char => LIRType.Char,
            TypeSymbol.DefaultType.IPtr => LIRType.IntPtr,
            TypeSymbol.DefaultType.Struct => new LIRTypeDeclarationType(type.FullyQualifiedName, true),
            TypeSymbol.DefaultType.Class => new LIRTypeDeclarationType(type.FullyQualifiedName, false),
            TypeSymbol.DefaultType.Interface => new LIRArrayType(new LIRPointerType(LIRType.Void), 2),
            TypeSymbol.DefaultType.TypeParameter => new LIRTypeParameter(type.Name),
            _ => throw new Exception($"Unknown type {type.KnownType}")
        };

        return elementType;
    }

    public static LIRFunctionType BuildFunctionType(MethodSymbol symbol, LIRType? instancePointerType = null, TypeSubstitution? substitution = null, IReadOnlyList<TypeParameterSymbol>? typeParameters = null)
    {
        var parameters = new List<LIRParameter>();

        if (instancePointerType != null)
            parameters.Add(new LIRParameter("self", instancePointerType));

        parameters.AddRange(symbol.Parameters.Select(p => new LIRParameter(p.Name, ConvertStorageType(p.Type!, substitution))));

        // A method monomorphization binds its own type parameters, so none remain; an instantiated type keeps the method's own parameters
        var remaining = typeParameters ?? (substitution == null ? symbol.TypeParameters : (IReadOnlyList<TypeParameterSymbol>)[]);

        return new LIRFunctionType(ConvertStorageType(symbol.ReturnType!, substitution), parameters.ToArray(), remaining.Select(tp => new LIRTypeParameter(tp.Name)).ToArray());
    }

    /// <summary> Converts <paramref name="type"/> to the LIR type it is stored as. </summary>
    public static LIRType ConvertStorageType(TypeSymbol type, TypeSubstitution? substitution = null)
    {
        if (substitution != null)
            type = substitution.Resolve(type);

        return type is ArrayTypeSymbol || type is TypeParameterSymbol || type.IsValueType || type.KnownType is TypeSymbol.DefaultType.Void or TypeSymbol.DefaultType.Interface ? ConvertType(type, substitution) : new LIRPointerType(ConvertType(type, substitution));
    }
}
