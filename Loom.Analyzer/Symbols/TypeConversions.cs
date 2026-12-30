using System.Runtime.CompilerServices;

namespace Loom.Analyzer.Symbols;

/// <summary>
/// The implicit and explicit conversions between <see cref="TypeSymbol"/>s.
/// </summary>
public static class TypeConversions
{
    /// <summary> Whether a value of type <paramref name="source"/> can be used where <paramref name="target"/> is expected. </summary>
    public static bool CanImplicitlyConvert(TypeSymbol? source, TypeSymbol? target)
    {
        if (source == null || target == null)
            return false;

        if (source is TypeParameterSymbol || target is TypeParameterSymbol)
            return true;

        if (IsArrayToVectorConversion(source, target))
            return true;

        if (source is ArrayTypeSymbol || target is ArrayTypeSymbol)
            return source is ArrayTypeSymbol { ElementType: var sourceElement, Size: var sourceSize }
                && target is ArrayTypeSymbol { ElementType: var targetElement, Size: var targetSize }
                && sourceSize == targetSize
                && CanImplicitlyConvert(sourceElement, targetElement);

        if (IsIdentical(source, target))
            return true;

        if (source.KnownType is TypeSymbol.DefaultType.Class or TypeSymbol.DefaultType.Struct && target.KnownType == TypeSymbol.DefaultType.Interface)
            return source.AllInterfaces.Any(contract => IsIdentical(contract, target));

        if (source.KnownType is TypeSymbol.DefaultType.Class or TypeSymbol.DefaultType.Struct || target.KnownType is TypeSymbol.DefaultType.Class or TypeSymbol.DefaultType.Struct)
            return false;

        if (target.KnownType == TypeSymbol.DefaultType.Void)
            return false;

        if (source.KnownType == TypeSymbol.DefaultType.Void)
            return false;

        if (IsNumericType(source.KnownType) && IsNumericType(target.KnownType))
            return IsLosslessNumericConversion(source.KnownType, target.KnownType);

        return false;
    }

    /// <summary> Whether a value of type <paramref name="source"/> can be explicitly cast to <paramref name="target"/>. </summary>
    public static bool CanExplicitlyConvert(TypeSymbol? source, TypeSymbol? target)
    {
        if (source == null || target == null)
            return false;

        if (CanImplicitlyConvert(source, target))
            return true;

        if (source is ArrayTypeSymbol || target is ArrayTypeSymbol)
            return source is ArrayTypeSymbol { ElementType: var sourceElement, Size: var sourceSize }
                && target is ArrayTypeSymbol { ElementType: var targetElement, Size: var targetSize }
                && sourceSize == targetSize
                && CanExplicitlyConvert(sourceElement, targetElement);

        if (IsNumericType(source.KnownType) && IsNumericType(target.KnownType))
            return true;

        return false;
    }

    /// <summary> The element type of the standard vector construction, or null for other types. </summary>
    public static TypeSymbol? GetVectorElementType(TypeSymbol? type) => type is ConstructedTypeSymbol { KnownType: TypeSymbol.DefaultType.Class, OriginalDefinition.FullyQualifiedName: "Standard::Vector", TypeArguments: [var element] } ? element : null;

    /// <summary> Whether an array can populate a new standard vector through implicit element conversions. </summary>
    public static bool IsArrayToVectorConversion(TypeSymbol source, TypeSymbol target) => source is ArrayTypeSymbol array && GetVectorElementType(target) is { } element && CanImplicitlyConvert(array.ElementType, element);

    /// <summary> Whether two types are the same type, rather than merely convertible between one another. </summary>
    public static bool IsIdentical(TypeSymbol source, TypeSymbol target) => ReferenceEquals(source, target) || (source, target) switch
    {
        (ArrayTypeSymbol left, ArrayTypeSymbol right) => left.Size == right.Size && IsIdentical(left.ElementType, right.ElementType),
        (ConstructedTypeSymbol left, ConstructedTypeSymbol right) => ReferenceEquals(left.OriginalDefinition, right.OriginalDefinition) && left.TypeArguments.Count == right.TypeArguments.Count && left.TypeArguments.Zip(right.TypeArguments).All(pair => IsIdentical(pair.First, pair.Second)),
        _ => false
    };

    /// <summary> Hashes the same semantic identity used by <see cref="IsIdentical"/>. </summary>
    internal static int IdentityHashCode(TypeSymbol type) => type switch
    {
        ArrayTypeSymbol array => HashCode.Combine(IdentityHashCode(array.ElementType), array.Size),
        ConstructedTypeSymbol constructed => constructed.TypeArguments.Aggregate(RuntimeHelpers.GetHashCode(constructed.OriginalDefinition), (hash, argument) => HashCode.Combine(hash, IdentityHashCode(argument))),
        _ => RuntimeHelpers.GetHashCode(type)
    };

    private static bool IsIntegerType(TypeSymbol.DefaultType type) => type switch
    {
        TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.I8 or TypeSymbol.DefaultType.I16 or TypeSymbol.DefaultType.I32 or TypeSymbol.DefaultType.I64 or TypeSymbol.DefaultType.I128 or TypeSymbol.DefaultType.UI8 or TypeSymbol.DefaultType.UI16 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.UI128 or TypeSymbol.DefaultType.IPtr or TypeSymbol.DefaultType.Char => true,
        _ => false
    };

    private static bool IsUnsignedIntegerType(TypeSymbol.DefaultType type) => type is TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.UI8 or TypeSymbol.DefaultType.UI16 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.UI128;

    private static bool IsFloatType(TypeSymbol.DefaultType type) => type is TypeSymbol.DefaultType.F32 or TypeSymbol.DefaultType.F64;

    private static bool IsNumericType(TypeSymbol.DefaultType type) => IsIntegerType(type) || IsFloatType(type);

    private static bool IsLosslessNumericConversion(TypeSymbol.DefaultType source, TypeSymbol.DefaultType target)
    {
        if (IsIntegerType(source) && IsIntegerType(target))
        {
            int sourceRank = GetIntegerRank(source);
            int targetRank = GetIntegerRank(target);
            bool sourceUnsigned = IsUnsignedIntegerType(source);
            bool targetUnsigned = IsUnsignedIntegerType(target);

            if (sourceUnsigned == targetUnsigned)
                return sourceRank <= targetRank;

            return sourceUnsigned && !targetUnsigned && sourceRank < targetRank;
        }

        if (IsFloatType(source) && IsFloatType(target))
            return GetFloatRank(source) <= GetFloatRank(target);

        if (IsIntegerType(source) && IsFloatType(target))
        {
            int precision = target == TypeSymbol.DefaultType.F32 ? 24 : 53;
            int integerRank = GetIntegerRank(source);

            return IsUnsignedIntegerType(source) ? integerRank <= precision : integerRank <= precision + 1;
        }

        return false;
    }

    private static int GetIntegerRank(TypeSymbol.DefaultType type) => type switch
    {
        TypeSymbol.DefaultType.Byte or TypeSymbol.DefaultType.I8 or TypeSymbol.DefaultType.UI8 => 8,
        TypeSymbol.DefaultType.I16 or TypeSymbol.DefaultType.UI16 => 16,
        TypeSymbol.DefaultType.I32 or TypeSymbol.DefaultType.UI32 or TypeSymbol.DefaultType.Char => 32,
        TypeSymbol.DefaultType.I64 or TypeSymbol.DefaultType.UI64 or TypeSymbol.DefaultType.IPtr => 64,
        TypeSymbol.DefaultType.I128 or TypeSymbol.DefaultType.UI128 => 128,
        _ => 0
    };

    private static int GetFloatRank(TypeSymbol.DefaultType type) => type switch
    {
        TypeSymbol.DefaultType.F32 => 32,
        TypeSymbol.DefaultType.F64 => 64,
        _ => 0
    };
}
