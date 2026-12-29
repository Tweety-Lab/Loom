using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.OpCodes;

namespace Loom.CodeGen.LLVM.Emitters.Instructions;

[InstructionEmitter]
internal class IntCastEmitter : IInstructionEmitter
{
    /// <inheritdoc/>
    public LIROpCode TargetOpCode => LIROpCode.IntCast;

    /// <inheritdoc/>
    public void Emit(LIRInstruction instruction, LLVMTranslationContext context)
    {
        if (instruction.Operands.Count < 1 || instruction.Result == null)
            throw new InvalidOperationException("intcast requires an integer operand and a result value.");

        LLVMValueRef value = context.ResolveValue(instruction.Operands[0]);
        LLVMTypeRef targetType = context.ResolveType(instruction.Result.Type);

        if (value.TypeOf == targetType)
        {
            context.ValueMap[instruction.Result] = value;
            return;
        }

        int sourceBits = (int)value.TypeOf.IntWidth;
        int targetBits = (int)targetType.IntWidth;

        context.ValueMap[instruction.Result] = sourceBits > targetBits ? context.Builder.BuildTruncOrBitCast(value, targetType, "casttmp") : !instruction.Operands[0].Type.IsSigned
                                                                                                                                            ? context.Builder.BuildZExtOrBitCast(value, targetType, "casttmp")
                                                                                                                                            : context.Builder.BuildSExtOrBitCast(value, targetType, "casttmp");
    }
}