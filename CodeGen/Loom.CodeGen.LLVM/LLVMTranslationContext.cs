using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.Objects;
using Loom.LIR.Metadata;

namespace Loom.CodeGen.LLVM;

/// <summary>
/// The current state of translation.
/// </summary>
internal class LLVMTranslationContext
{
    public Dictionary<LIRType, LLVMTypeRef> TypeMap { get; set; } = new Dictionary<LIRType, LLVMTypeRef>();

    public LLVMContextRef Context { get; set; }
    public LLVMModuleRef Module {  get; set; }

    public LLVMBuilderRef Builder { get; set; }

    public Dictionary<LIRFunction, LLVMValueRef> FunctionMap { get; set; } = new Dictionary<LIRFunction, LLVMValueRef>();
    public Dictionary<LIRBasicBlock, LLVMBasicBlockRef> BlockMap { get; set; } = new(); // TODO: Is this needed?
    public Dictionary<LIRValue, LLVMValueRef> ValueMap { get; set; } = new();

    /// <summary> Resolves an <see cref="LIRType"/> to its LLVM type, creating pointer types on demand. </summary>
    public LLVMTypeRef ResolveType(LIRType type)
    {
        if (TypeMap.TryGetValue(type, out LLVMTypeRef result))
            return result;

        if (type is LIRPointerType { PointeeType: var pointee })
            return LLVMTypeRef.CreatePointer(ResolveType(pointee), 0);

        if (type is LIRArrayType { ElementType: var elementType, Size: var size })
            return LLVMTypeRef.CreateArray(ResolveType(elementType), (uint)size);

        if (type is LIRFunctionType function)
            return LLVMTypeRef.CreateFunction(ResolveType(function.ReturnType), function.Parameters.Select(parameter => ResolveType(parameter.Type)).ToArray());

        if (type is LIRVirtualTableType table)
        {
            var fields = table.Slots.Select(slot => LLVMTypeRef.CreatePointer(ResolveType(slot), 0)).ToArray();
            var aggregate = Context.GetStructType(fields, false);
            TypeMap[type] = aggregate;
            return aggregate;
        }

        if (type is LIRIntType integer)
            return LLVMTypeRef.CreateInt((uint)integer.Bits);

        if (type is LIRFloatType { Bits: 32 })
            return LLVMTypeRef.Float;

        if (type is LIRFloatType { Bits: 64 })
            return LLVMTypeRef.Double;

        throw type is LIRTypeParameter ? new InvalidOperationException($"Generic template containing '{type}' reached code generation; only instantiations may be translated.") : new InvalidOperationException($"Unhandled LIR type: {type.GetType().Name}");
    }

    public LLVMValueRef ResolveValue(LIRValue value)
    {
        if (ValueMap.TryGetValue(value, out LLVMValueRef result))
            return result;

        if (value is LIRMetadataReference reference)
        {
            var global = Module.GetNamedGlobal($"{reference.Category}::{reference.Name}");
            if (global.Handle == IntPtr.Zero)
                throw new InvalidOperationException($"Missing metadata '{reference.Category}::{reference.Name}'.");
            ValueMap[value] = global;
            return global;
        }

        if (value is LIRConstantCharValue charConst)
        {
            var llvmVal = LLVMValueRef.CreateConstInt(TypeMap[charConst.Type], (ulong)charConst.Value);
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRConstantIntValue intConst)
        {
            var llvmVal = LLVMValueRef.CreateConstInt(TypeMap[intConst.Type], (ulong)intConst.Value);
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRConstantBoolValue boolConst)
        {
            var llvmVal = LLVMValueRef.CreateConstInt(TypeMap[boolConst.Type], boolConst.Value ? 1UL : 0UL);
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRConstantFloatValue floatConst)
        {
            var llvmVal = LLVMValueRef.CreateConstReal(ResolveType(floatConst.Type), floatConst.Value);
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRConstantArrayValue arrayConst)
        {
            var llvmElementType = ResolveType(((LIRArrayType)arrayConst.Type).ElementType);
            var llvmVal = LLVMValueRef.CreateConstArray(llvmElementType, arrayConst.Elements.Select(ResolveValue).ToArray());
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRVirtualTableValue table)
        {
            var initializer = LLVMValueRef.CreateConstStruct(table.Slots.Select(slot => ResolveValue(slot.Implementation)).ToArray(), false);
            ValueMap[value] = initializer;
            return initializer;
        }

        if (value is LIRNullValue nullValue)
        {
            var llvmVal = LLVMValueRef.CreateConstNull(ResolveType(nullValue.Type));
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRDefaultValue defaultValue)
        {
            var llvmVal = LLVMValueRef.CreateConstNull(ResolveType(defaultValue.Type));
            ValueMap[value] = llvmVal;
            return llvmVal;
        }

        if (value is LIRFunction funcValue)
            if (FunctionMap.TryGetValue(funcValue, out var llvmFunc))
                return llvmFunc;

        throw new InvalidOperationException("Could not resolve value");
    }
}
