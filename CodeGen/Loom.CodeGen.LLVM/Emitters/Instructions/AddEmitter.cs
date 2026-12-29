using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.OpCodes;

namespace Loom.CodeGen.LLVM.Emitters.Instructions;

[InstructionEmitter]
internal class AddEmitter : IInstructionEmitter
{
    /// <inheritdoc/>
    public LIROpCode TargetOpCode => LIROpCode.Add;

    /// <inheritdoc/>
    public void Emit(LIRInstruction instruction, LLVMTranslationContext context)
    {
        if (instruction.Result == null)
            throw new InvalidOperationException("Add must produce a result.");

        if (instruction.Operands.Count < 2)
            throw new InvalidOperationException("Add requires two operands.");

        LLVMValueRef lhs = context.ResolveValue(instruction.Operands[0]);
        LLVMValueRef rhs = context.ResolveValue(instruction.Operands[1]);

        LLVMValueRef result = instruction.Operands[0].Type is LIRFloatType ? context.Builder.BuildFAdd(lhs, rhs, "addtmp") : context.Builder.BuildAdd(lhs, rhs, "addtmp");

        context.ValueMap[instruction.Result] = result;
    }
}
