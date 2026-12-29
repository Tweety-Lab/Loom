using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.OpCodes;

namespace Loom.CodeGen.LLVM.Emitters.Instructions;

[InstructionEmitter]
internal class ModEmitter : IInstructionEmitter
{
    /// <inheritdoc/>
    public LIROpCode TargetOpCode => LIROpCode.Mod;

    /// <inheritdoc/>
    public void Emit(LIRInstruction instruction, LLVMTranslationContext context)
    {
        if (instruction.Result == null)
            throw new InvalidOperationException("Mod must produce a result.");

        if (instruction.Operands.Count < 2)
            throw new InvalidOperationException("Mod requires two operands.");

        LLVMValueRef lhs = context.ResolveValue(instruction.Operands[0]);
        LLVMValueRef rhs = context.ResolveValue(instruction.Operands[1]);

        LLVMValueRef result = instruction.Operands[0].Type is LIRFloatType ? context.Builder.BuildFRem(lhs, rhs, "remtmp") : instruction.Operands[0].Type.IsSigned
                                                                                                                            ? context.Builder.BuildSRem(lhs, rhs, "remtmp")
                                                                                                                            : context.Builder.BuildURem(lhs, rhs, "remtmp");

        context.ValueMap[instruction.Result] = result;
    }
}