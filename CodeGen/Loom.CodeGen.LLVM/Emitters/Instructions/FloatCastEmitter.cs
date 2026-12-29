using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.OpCodes;

namespace Loom.CodeGen.LLVM.Emitters.Instructions;

[InstructionEmitter]
internal class FloatCastEmitter : IInstructionEmitter
{
    /// <inheritdoc/>
    public LIROpCode TargetOpCode => LIROpCode.FloatCast;

    /// <inheritdoc/>
    public void Emit(LIRInstruction instruction, LLVMTranslationContext context)
    {
        if (instruction.Operands.Count < 1 || instruction.Result == null)
            throw new InvalidOperationException("floatcast requires a numeric operand and a result value.");

        LLVMValueRef value = context.ResolveValue(instruction.Operands[0]);
        LLVMTypeRef targetType = context.ResolveType(instruction.Result.Type);

        if (value.TypeOf == targetType)
        {
            context.ValueMap[instruction.Result] = value;
            return;
        }

        LIRType source = instruction.Operands[0].Type;
        LIRType target = instruction.Result.Type;

        // so ugly
        LLVMValueRef result = (source, target) switch
        {
            (LIRFloatType sourceFloat, LIRFloatType targetFloat) when targetFloat.Bits > sourceFloat.Bits => context.Builder.BuildFPExt(value, targetType, "casttmp"),
            (LIRFloatType, LIRFloatType) => context.Builder.BuildFPTrunc(value, targetType, "casttmp"),
            (_, LIRFloatType) when source.IsSigned => context.Builder.BuildSIToFP(value, targetType, "casttmp"),
            (_, LIRFloatType) => context.Builder.BuildUIToFP(value, targetType, "casttmp"),
            (LIRFloatType, _) when target.IsSigned => context.Builder.BuildFPToSI(value, targetType, "casttmp"),
            (LIRFloatType, _) => context.Builder.BuildFPToUI(value, targetType, "casttmp"),
            _ => throw new InvalidOperationException($"Unsupported numeric cast from '{source}' to '{target}'.")
        };

        context.ValueMap[instruction.Result] = result;
    }
}
