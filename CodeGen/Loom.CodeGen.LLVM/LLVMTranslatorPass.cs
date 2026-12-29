using LLVMSharp.Interop;
using Loom.CodeGen.LLVM.Emitters;
using Loom.LIR;
using Loom.LIR.Objects;
using Loom.LIR.Passes;

namespace Loom.CodeGen.LLVM;

/// <summary>
/// A <see cref="LIRLayeredPass"/> that translates a <see cref="LIRCompilationUnit"/> into an LLVM module.
/// </summary>
public class LLVMTranslatorPass : LIRLayeredPass
{
    /// <summary> The translated LLVM module, set after <see cref="Run"/> has completed. </summary>
    public LLVMModuleRef Result { get; private set; }

    /// <summary> The bitness of the target being compiled for, either 32 or 64. </summary>
    public uint Bitness { get; }

    /// <summary> Initializes a translator for the host bitness. </summary>
    public LLVMTranslatorPass() : this((uint)(System.IntPtr.Size * 8)) { }

    /// <summary> Initializes a translator for a target with the given <paramref name="bitness"/>, either 32 or 64. </summary>
    public LLVMTranslatorPass(uint bitness)
    {
        if (bitness is not (32 or 64))
            throw new ArgumentOutOfRangeException(nameof(bitness), "Bitness must be 32 or 64.");

        Bitness = bitness;
    }

    private LLVMTranslationContext translationContext = null!;
    private FunctionEmitter functionEmitter = null!;
    private BlockEmitter blockEmitter = null!;
    private InstructionEmitter instructionEmitter = null!;

    /// <inheritdoc />
    public override void Run(LIRCompilationUnit unit)
    {
        LLVMContextRef llvmContext = LLVMContextRef.Global;

        translationContext = new LLVMTranslationContext()
        {
            TypeMap =
            {
                [LIRType.Void] = LLVMTypeRef.Void,
                [LIRType.Boolean] = LLVMTypeRef.Int1,
                [LIRType.Byte] = LLVMTypeRef.Int8,
                [LIRType.Int8] = LLVMTypeRef.Int8,
                [LIRType.Int16] = LLVMTypeRef.Int16,
                [LIRType.Int32] = LLVMTypeRef.Int32,
                [LIRType.Int64] = LLVMTypeRef.Int64,
                [LIRType.Int128] = LLVMTypeRef.CreateInt(128),
                [LIRType.UInt8] = LLVMTypeRef.Int8,
                [LIRType.UInt16] = LLVMTypeRef.Int16,
                [LIRType.UInt32] = LLVMTypeRef.Int32,
                [LIRType.UInt64] = LLVMTypeRef.Int64,
                [LIRType.UInt128] = LLVMTypeRef.CreateInt(128),
                [LIRType.Float32] = LLVMTypeRef.Float,
                [LIRType.Float64] = LLVMTypeRef.Double,
                [LIRType.Char] = LLVMTypeRef.Int32,
                [LIRType.IntPtr] = LLVMTypeRef.CreateInt(Bitness),
            },

            Context = llvmContext,
            Module = llvmContext.CreateModuleWithName(unit.Name),
            Builder = llvmContext.CreateBuilder()
        };

        // Register struct types so alloca/load/store can resolve them
        foreach (var structObj in unit.TypeDeclarations)
            translationContext.TypeMap[structObj.Type] = llvmContext.CreateNamedStruct(structObj.Name);

        // Set struct bodies once every struct type is registered so field access (getelementptr) is valid
        foreach (var structObj in unit.TypeDeclarations)
        {
            if (structObj.IsGeneric)
                continue;

            LLVMTypeRef structType = translationContext.TypeMap[structObj.Type];
            LLVMTypeRef[] fieldTypes = structObj.Fields.Select(f => translationContext.ResolveType(f.Type)).ToArray();
            structType.StructSetBody(fieldTypes, false);
        }

        // Dispatch table initializers contain function addresses so declare them before metadata (globals)
        functionEmitter = new FunctionEmitter(translationContext);
        foreach (var function in unit.AllFunctions)
            RunOnFunction(function);

        // Emit metadata (globals)
        MetadataEmitter metaEmitter = new MetadataEmitter(translationContext);
        foreach (var metaType in unit.Metadata)
            metaEmitter.Emit((metaType.Key, metaType.Value));

        blockEmitter = new BlockEmitter(translationContext);
        instructionEmitter = new InstructionEmitter(translationContext);

        base.Run(unit);

        Result = translationContext.Module;
    }

    /// <inheritdoc/>
    protected override void RunOnFunction(LIRFunction func)
    {
        if (func.Type.TypeParameters.Length > 0)
            return;

        if (translationContext.FunctionMap.ContainsKey(func))
            return;

        functionEmitter.Emit(func);
    }

    /// <inheritdoc/>
    protected override void RunOnBlock(LIRBasicBlock block)
    {
        if (block.Parent.Type.TypeParameters.Length > 0)
            return;

        blockEmitter.Emit(block);
    }

    /// <inheritdoc/>
    protected override void RunOnInstruction(LIRBasicBlock block, LIRInstruction inst)
    {
        if (block.Parent.Type.TypeParameters.Length > 0)
            return;

        instructionEmitter.Emit(block, inst);
    }

}
