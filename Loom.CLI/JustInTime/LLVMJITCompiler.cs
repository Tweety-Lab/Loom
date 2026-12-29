
using LLVMSharp.Interop;
using Loom.Analyzer.Symbols;
using Loom.LIR;
using Loom.LIR.Generation;
using Loom.LIR.Objects;

namespace Loom.CLI.JustInTime;

public sealed class LLVMJITCompiler : IJITCompiler
{
    /// <summary> The project being compiled. </summary>
    /// <remarks> This is set by <see cref="TryInitialize(LoomProject)"/>.</remarks>
    public LoomProject? Project { get; private set; }

    /// <inheritdoc/>
    public bool TryInitialize(LoomProject project)
    {
        if (!LLVMTarget.TryInitialize(LLVMTarget.DefaultTargetTriple, out _))
            return false;

        Project = project;

        return true;
    }

    /// <inheritdoc/>
    public bool TryExecute(MethodSymbol method, out IJITResult? jitResult)
    {
        jitResult = null;
        if (Project == null)
            return false;

        LIRCompilationUnit unit = Project.CompilationContext.CompilationUnits.First(unit => unit.AllFunctions.Any(function => function.Name == LinkageNameResolver.LinkageName(method)));

        if (!LLVMTarget.TryCreateTargetMachine(LLVMTarget.DefaultTargetTriple, Project.CompilationContext.SettingsContext, out LLVMTargetMachineRef machine, out string? targetError))
        {
            Console.WriteLine(targetError);
            return false;
        }

        LLVMModuleRef module;

        try
        {
            uint bitness = LLVMTarget.GetBitness(machine);
            module = LLVMTarget.Translate(unit, bitness);
            LLVMTarget.ApplySettings(module, Project.CompilationContext.SettingsContext);
            LLVMTarget.SetModuleTarget(module, machine, LLVMTarget.DefaultTargetTriple);

            if (!LLVMTarget.TryOptimize(module, machine, Project.CompilationContext.SettingsContext, out string? optimizeError))
            {
                Console.WriteLine(optimizeError);
                return false;
            }
        }
        finally
        {
            LLVMTarget.DisposeTargetMachine(machine);
        }

        Console.WriteLine("===== LLVM IR =====");
        Console.WriteLine(module.ToString());

        if (!LLVMTarget.TryVerify(module, out string? verificationError))
        {
            Console.WriteLine(verificationError);
            return false;
        }

        LLVMExecutionEngineRef engine = module.CreateExecutionEngine();
        LLVMValueRef main = module.GetNamedFunction(LinkageNameResolver.LinkageName(method));
        LLVMGenericValueRef result = engine.RunFunction(main, []);

        jitResult = new LLVMJITResult { Value = result };

        return true;
    }
}

public readonly struct LLVMJITResult : IJITResult
{
    public LLVMGenericValueRef Value { get; init; }

    /// <inheritdoc/>
    public unsafe int ToInt32() => (int)LLVM.GenericValueToInt(Value, 1);

    /// <inheritdoc/>
    public unsafe long ToInt64() => (long)LLVM.GenericValueToInt(Value, 1);
}