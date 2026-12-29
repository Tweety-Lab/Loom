using LLVMSharp.Interop;
using Loom.LIR;
using Loom.LIR.OpCodes;

namespace Loom.CodeGen.LLVM.Emitters.Instructions;

/// <summary>
/// Base class for integer and floating-point comparison emitters.
/// </summary>
internal abstract class ComparisonEmitter : IInstructionEmitter
{
    /// <summary> The LLVM integer predicate used by this comparison. </summary>
    protected abstract LLVMIntPredicate Predicate { get; }

    /// <inheritdoc/>
    public abstract LIROpCode TargetOpCode { get; }

    /// <inheritdoc/>
    public void Emit(LIRInstruction instruction, LLVMTranslationContext context)
    {
        if (instruction.Result == null)
            throw new InvalidOperationException($"{TargetOpCode.Name} must produce a result.");

        if (instruction.Operands.Count < 2)
            throw new InvalidOperationException($"{TargetOpCode.Name} requires two operands.");

        LLVMValueRef lhs = context.ResolveValue(instruction.Operands[0]);
        LLVMValueRef rhs = context.ResolveValue(instruction.Operands[1]);

        if (instruction.Operands[0].Type is LIRFloatType)
        {
            var realPredicate = Predicate switch
            {
                LLVMIntPredicate.LLVMIntEQ => LLVMRealPredicate.LLVMRealOEQ,
                LLVMIntPredicate.LLVMIntNE => LLVMRealPredicate.LLVMRealUNE,
                LLVMIntPredicate.LLVMIntSLT => LLVMRealPredicate.LLVMRealOLT,
                LLVMIntPredicate.LLVMIntSGT => LLVMRealPredicate.LLVMRealOGT,
                LLVMIntPredicate.LLVMIntSLE => LLVMRealPredicate.LLVMRealOLE,
                LLVMIntPredicate.LLVMIntSGE => LLVMRealPredicate.LLVMRealOGE,
                _ => throw new InvalidOperationException($"Unsupported floating-point comparison predicate: {Predicate}")
            };

            context.ValueMap[instruction.Result] = context.Builder.BuildFCmp(realPredicate, lhs, rhs, "cmptmp");
            return;
        }

        var predicate = !instruction.Operands[0].Type.IsSigned ? Predicate switch
        {
            LLVMIntPredicate.LLVMIntSLT => LLVMIntPredicate.LLVMIntULT,
            LLVMIntPredicate.LLVMIntSGT => LLVMIntPredicate.LLVMIntUGT,
            LLVMIntPredicate.LLVMIntSLE => LLVMIntPredicate.LLVMIntULE,
            LLVMIntPredicate.LLVMIntSGE => LLVMIntPredicate.LLVMIntUGE,
            _ => Predicate
        } : Predicate;

        LLVMValueRef result = context.Builder.BuildICmp(predicate, lhs, rhs, "cmptmp");

        context.ValueMap[instruction.Result] = result;
    }
}