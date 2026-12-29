using Loom.LIR.OpCodes;

namespace Loom.LIR.Objects;

/// <summary>
/// Handles writing of Loom Intermediate Representation (LIR) into <see cref="FunctionBuilder"/>s.
/// </summary>
public class LIRGenerator
{
    /// <summary> Returns the next available temporary register. </summary>
    public int NextTemp => currentTemp++;

    /// <summary> The current LIR writing block. </summary>
    public LIRBasicBlock WritingBlock
    {
        get => field;
        set
        {
            if (!function.Blocks.Contains(value))
                throw new ArgumentException($"Block '{value}' is not part of the function '{function.Name}'.");

            field = value;
        }
    }

    private int currentTemp = 0;
    private LIRFunction function;

    /// <summary> Initializes a new instance of the <see cref="LIRGenerator"/> class. </summary>
    public LIRGenerator(LIRFunction function)
    {
        this.function = function;
        LIRBasicBlock entry = new LIRBasicBlock("entry", function);
        function.Blocks.Add(entry);

        WritingBlock = entry;
    }

    public LIRBasicBlock CreateBlock(string name)
    {
        var block = new LIRBasicBlock(name, function);
        function.Blocks.Add(block);
        return block;
    }

    public void SwitchTo(LIRBasicBlock block) => WritingBlock = block;

    /// <summary> Emits a <see cref="LIROpCode"/> to the current LIR stream. </summary>
    /// <param name="opCode"> The opcode to emit. </param>
    /// <param name="resultType"> The type of the result (if any). </param>
    /// <param name="operands"> The operands to emit. </param>
    /// <returns> The result of the emitted instruction or null if the instruction has no result. </returns>
    public LIRTempValue Emit(LIROpCode opCode, LIRType? resultType = null, params LIRValue[] operands) => Emit(WritingBlock, false, opCode, resultType, operands);

    /// <summary> Emits an <see cref="LIROpCode"/> that executes just before the terminator of the current block.
    /// </summary>
    /// <param name="opCode"> The opcode to emit. </param>
    /// <param name="resultType"> The type of the result (if any). </param>
    /// <param name="operands"> The operands to emit. </param>
    /// <returns> The result of the emitted instruction or null if the instruction has no result. </returns>
    public LIRTempValue EmitBeforeTerminator(LIROpCode opCode, LIRType? resultType = null, params LIRValue[] operands) => Emit(WritingBlock, true, opCode, resultType, operands);

    private LIRTempValue Emit(LIRBasicBlock block, bool beforeTerminator, LIROpCode opCode, LIRType? resultType, LIRValue[] operands)
    {
        LIRTempValue? result = null;

        if (opCode.HasResult && resultType == null)
            throw new ArgumentNullException(nameof(resultType));

        // A void function call has a result operand but produces no value
        if (opCode.HasResult && resultType != LIRType.Void)
            result = new LIRTempValue(currentTemp++.ToString(), resultType!);

        LIRInstruction instruction = new(opCode, operands.ToList()) { Result = result };

        if (beforeTerminator)
            block.EmitBeforeTerminator(instruction);
        else
            block.Emit(instruction);

        return result!;
    }

    public void EmitReturn(LIRValue? value = null)
    {
        if (value == null)
            Emit(LIROpCode.Return, null);
        else
            Emit(LIROpCode.Return, null, EmitConvert(value, function.Type.ReturnType));
    }

    public LIRTempValue EmitAdd(LIRValue left, LIRValue right) => Emit(LIROpCode.Add, left.Type, left, right);
    public LIRTempValue EmitSub(LIRValue left, LIRValue right) => Emit(LIROpCode.Sub, left.Type, left, right);
    public LIRTempValue EmitMul(LIRValue left, LIRValue right) => Emit(LIROpCode.Mul, left.Type, left, right);
    public LIRTempValue EmitDiv(LIRValue left, LIRValue right) => Emit(LIROpCode.Div, left.Type, left, right);
    public LIRTempValue EmitMod(LIRValue left, LIRValue right) => Emit(LIROpCode.Mod, left.Type, left, right);

    public LIRTempValue EmitLoad(LIRValue pointer)
    {
        var pointeeType = ((LIRPointerType)pointer.Type).PointeeType;
        return Emit(LIROpCode.Load, pointeeType, pointer);
    }

    public void EmitStore(LIRValue value, LIRValue address)
    {
        if (address.Type is LIRPointerType pointer)
            value = EmitConvert(value, pointer.PointeeType);

        Emit(LIROpCode.Store, null, value, address);
    }

    public LIRTempValue EmitAlloca(LIRType type) => Emit(LIROpCode.Alloca, new LIRPointerType(type));

    /// <summary> Emits the address of <paramref name="field"/> within the instance pointed to by <paramref name="instancePointer"/>. </summary>
    public LIRTempValue EmitGetField(LIRValue instancePointer, LIRField field) => Emit(LIROpCode.GetField, new LIRPointerType(field.Type), instancePointer, field);

    /// <summary> Emits the address of an element within an array. </summary>
    public LIRTempValue EmitGetElement(LIRValue arrayPointer, LIRValue index)
    {
        var pointee = ((LIRPointerType)arrayPointer.Type).PointeeType;
        var element = pointee is LIRArrayType array ? array.ElementType : pointee;
        return Emit(LIROpCode.GetElement, new LIRPointerType(element), arrayPointer, index);
    }

    /// <summary> Emits the size of <paramref name="type"/> in bytes. </summary>
    public LIRTempValue EmitSizeOf(LIRType type) => Emit(LIROpCode.SizeOf, LIRType.Int64, new LIRTypeValue(type));

    /// <summary> Emits the integer representation of the address held by <paramref name="value"/>. </summary>
    public LIRTempValue EmitPtrToInt(LIRValue value) => Emit(LIROpCode.PtrToInt, LIRType.IntPtr, value);

    /// <summary> Emits the pointer of type <paramref name="type"/> holding the integer address held by <paramref name="value"/>. </summary>
    public LIRTempValue EmitIntToPtr(LIRValue value, LIRPointerType type) => Emit(LIROpCode.IntToPtr, type, value);

    /// <summary> Emits <paramref name="value"/> converted to <paramref name="type"/>, or the value itself when no conversion is needed. </summary>
    public LIRValue EmitConvert(LIRValue value, LIRType type)
    {
        if (value.Type == type)
            return value;

        if (value.Type is LIRPointerType && type is LIRPointerType)
            return Emit(LIROpCode.PointerCast, type, value);

        if (IsIntegerType(value.Type) && IsIntegerType(type))
            return Emit(LIROpCode.IntCast, type, value);

        if (IsNumericType(value.Type) && IsNumericType(type))
            return Emit(LIROpCode.FloatCast, type, value);

        if (value.Type is LIRPointerType && type is LIRIntPtrType)
            return Emit(LIROpCode.PtrToInt, type, value);

        if (value.Type is LIRIntPtrType && type is LIRPointerType)
            return Emit(LIROpCode.IntToPtr, type, value);

        return value;
    }

    /// <summary> Whether <paramref name="type"/> is one of the built-in integer types. </summary>
    public static bool IsIntegerType(LIRType type) => type is LIRByteType or LIRIntType or LIRIntPtrType or LIRCharType;

    /// <summary> Whether <paramref name="type"/> is one of the built-in floating-point types. </summary>
    public static bool IsFloatType(LIRType type) => type is LIRFloatType;

    /// <summary> Whether <paramref name="type"/> is a built-in integer or floating-point type. </summary>
    public static bool IsNumericType(LIRType type) => IsIntegerType(type) || IsFloatType(type);

    /// <summary> Emits a call using the target operand's function signature. </summary>
    public LIRTempValue EmitCall(LIRValue target, params LIRValue[] arguments) => EmitCallCore(target, null, arguments);

    /// <summary> Emits a call with an explicit receiver using the target operand's function signature. </summary>
    public LIRTempValue EmitCallInstanced(LIRValue target, LIRValue receiver, params LIRValue[] arguments) => EmitCallCore(target, receiver, arguments);

    private LIRTempValue EmitCallCore(LIRValue target, LIRValue? receiver, LIRValue[] arguments)
    {
        var signature = target.Type switch
        {
            LIRFunctionType direct => direct,
            LIRPointerType { PointeeType: LIRFunctionType indirect } => indirect,
            _ => throw new ArgumentException("A call target must have a function type or point to one.", nameof(target))
        };

        var coerced = CoerceArguments(signature.Parameters, arguments, receiver == null ? 0 : 1);
        LIRValue[] operands = receiver == null ? [target, .. coerced] : [target, receiver, .. coerced];

        return Emit(receiver == null ? LIROpCode.Call : LIROpCode.CallInstanced, signature.ReturnType, operands);
    }

    private LIRValue[] CoerceArguments(LIRParameter[] parameters, LIRValue[] arguments, int skip = 0)
    {
        var coerced = new LIRValue[arguments.Length];

        for (int index = 0; index < arguments.Length; index++)
        {
            int parameter = index + skip;
            coerced[index] = parameter < parameters.Length ? EmitConvert(arguments[index], parameters[parameter].Type) : arguments[index];
        }

        return coerced;
    }

    public LIRTempValue EmitCmpEq(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpEq, LIRType.Boolean, left, right);
    public LIRTempValue EmitCmpNe(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpNe, LIRType.Boolean, left, right);
    public LIRTempValue EmitCmpLt(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpLt, LIRType.Boolean, left, right);
    public LIRTempValue EmitCmpGt(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpGt, LIRType.Boolean, left, right);
    public LIRTempValue EmitCmpLe(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpLe, LIRType.Boolean, left, right);
    public LIRTempValue EmitCmpGe(LIRValue left, LIRValue right) => Emit(LIROpCode.CmpGe, LIRType.Boolean, left, right);

    public void EmitCondBr(LIRValue condition, LIRBasicBlock trueTarget, LIRBasicBlock falseTarget) => Emit(LIROpCode.CondBr, null, condition, new LIRBlockValue(trueTarget), new LIRBlockValue(falseTarget));

    public void EmitBr(LIRBasicBlock target) => Emit(LIROpCode.Br, null, new LIRBlockValue(target));
}
