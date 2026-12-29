
namespace Loom.LIR;

public abstract record LIRType
{
    // Worth thinking about if we should just have LIRType.Byte = LIRIntType(8, false) instead of having every LIRType carry signage info

    /// <summary> Whether integer operations treat this type as signed. </summary>
    /// <remarks> <see langword="false"/> when non-integer type. </remarks>
    public virtual bool IsSigned => false;

    public static readonly LIRIntType Int8 = new(8);
    public static readonly LIRIntType Int16 = new(16);
    public static readonly LIRIntType Int32 = new(32);
    public static readonly LIRIntType Int64 = new(64);
    public static readonly LIRIntType Int128 = new(128);
    public static readonly LIRIntType UInt8 = new(8, false);
    public static readonly LIRIntType UInt16 = new(16, false);
    public static readonly LIRIntType UInt32 = new(32, false);
    public static readonly LIRIntType UInt64 = new(64, false);
    public static readonly LIRIntType UInt128 = new(128, false);
    public static readonly LIRIntPtrType IntPtr = new();
    public static readonly LIRVoidType Void = new();
    public static readonly LIRBoolType Boolean = new();
    public static readonly LIRCharType Char = new();
    public static readonly LIRByteType Byte = new();
    public static readonly LIRFloatType Float32 = new(32);
    public static readonly LIRFloatType Float64 = new(64);
}

public record LIRIntType(int Bits, bool Signed = true) : LIRType
{
    /// <inheritdoc/>
    public override bool IsSigned => Signed;
}

public record LIRIntPtrType() : LIRType
{
    /// <inheritdoc/>
    public override bool IsSigned => true;
}

public record LIRVoidType() : LIRType;
public record LIRBoolType() : LIRType;

public record LIRCharType() : LIRType
{
    /// <inheritdoc/>
    public override bool IsSigned => true;
}

public record LIRByteType() : LIRType;
public record LIRFloatType(int Bits) : LIRType;

public record LIRPointerType(LIRType PointeeType) : LIRType;
public record LIRArrayType(LIRType ElementType, int Size) : LIRType;
public record LIRTypeDeclarationType(string Name, bool IsValueType) : LIRType;

public record LIRParameter(string Name, LIRType Type);
public record LIRTypeParameter(string Name) : LIRType;
public record LIRFunctionType(LIRType ReturnType, LIRParameter[] Parameters, LIRTypeParameter[] TypeParameters) : LIRType;
