using LLVMSharp.Interop;
using Loom.CodeGen.LLVM;
using Loom.Common;
using Loom.LIR;
using Loom.LIR.Objects;

namespace Loom.CLI;

internal static class LLVMTarget
{
    private static readonly object InitializationLock = new();
    private static bool initialized;

    /// <summary> The default target triple for the host platform. </summary>
    public static string DefaultTargetTriple => LLVMTargetRef.DefaultTriple;

    /// <summary> Initializes LLVM for <paramref name="targetTriple"/> and its assembly components. </summary>
    /// <returns> <see langword="true"/> if initialization succeeded; otherwise, <see langword="false"/>. </returns>
    public static bool TryInitialize(string? targetTriple, out string? error)
    {
        error = null;

        lock (InitializationLock)
        {
            if (!initialized)
            {
                LLVM.InitializeAllTargetInfos();
                LLVM.InitializeAllTargets();
                LLVM.InitializeAllTargetMCs();
                LLVM.InitializeAllAsmPrinters();
                LLVM.InitializeAllAsmParsers();
                LLVM.InitializeAllDisassemblers();
                initialized = true;
            }
        }

        string triple = string.IsNullOrWhiteSpace(targetTriple) ? DefaultTargetTriple : targetTriple;

        if (!LLVMTargetRef.TryGetTargetFromTriple(triple, out _, out string targetError))
        {
            error = $"Could not resolve target '{triple}': {targetError}";
            return false;
        }

        return true;
    }

    /// <summary> Translates <paramref name="unit"/> into an LLVM module. </summary>
    public static LLVMModuleRef Translate(LIRCompilationUnit unit, uint bitness)
    {
        LLVMTranslatorPass translator = new(bitness);
        translator.Run(unit);
        return translator.Result;
    }

    /// <summary> Gets the bitness, either 32 or 64, for <paramref name="machine"/>. </summary>
    public static unsafe uint GetBitness(LLVMTargetMachineRef machine)
    {
        LLVMTargetDataRef dataLayout = machine.CreateTargetDataLayout();

        try
        {
            return LLVM.PointerSize(dataLayout) * 8;
        }
        finally
        {
            LLVM.DisposeTargetData(dataLayout);
        }
    }

    /// <summary> Translates all compilation units of <paramref name="project"/> into one LLVM module for <paramref name="machine"/>. </summary>
    public static bool TryTranslate(LoomProject project, LLVMTargetMachineRef machine, out LLVMModuleRef module, out string? error)
    {
        error = null;
        module = default;
        bool hasModule = false;
        uint bitness = GetBitness(machine);

        foreach (var unit in project.CompilationContext.CompilationUnits)
        {
            LLVMModuleRef translated = Translate(unit, bitness);

            if (!hasModule)
            {
                module = translated;
                hasModule = true;
                continue;
            }

            bool failed;

            unsafe
            {
                failed = LLVM.LinkModules2(module, translated) != 0;
            }

            if (failed)
            {
                error = "Failed to link LLVM modules.";
                module.Dispose();
                return false;
            }
        }

        if (!hasModule)
            error = "The project did not produce any LLVM modules.";
        else
            ApplySettings(module, project.CompilationContext.SettingsContext);

        return hasModule;
    }

    /// <summary> Applies code generation settings from <paramref name="settings"/> to <paramref name="module"/>. </summary>
    public static void ApplySettings(LLVMModuleRef module, SettingsContext settings)
    {
        switch (settings.OptimizationLevel)
        {
            case OptimizationLevel.Size:
                AddFunctionAttribute(module, "optsize");
                break;

            case OptimizationLevel.SizeAggressive:
                AddFunctionAttribute(module, "optsize");
                AddFunctionAttribute(module, "minsize");
                break;
        }
    }

    private static unsafe void AddFunctionAttribute(LLVMModuleRef module, string name)
    {
        using MarshaledString marshaledName = new(name);
        uint kind = LLVM.GetEnumAttributeKindForName(marshaledName.Value, (nuint)name.Length);

        if (kind == 0)
            return;

        LLVMAttributeRef attribute = module.Context.CreateEnumAttribute(kind, 0);

        for (LLVMValueRef function = module.FirstFunction; function.Handle != IntPtr.Zero; function = function.NextFunction)
        {
            if (function.IsDeclaration)
                continue;

            function.AddAttributeAtIndex(LLVMAttributeIndex.LLVMAttributeFunctionIndex, attribute);
        }
    }

    /// <summary> Verifies <paramref name="module"/>. </summary>
    public static bool TryVerify(LLVMModuleRef module, out string? error)
    {
        error = null;

        if (module.TryVerify(LLVMVerifierFailureAction.LLVMPrintMessageAction, out string message))
            return true;

        error = $"Failed to verify the generated LLVM module: {message}";
        return false;
    }

    /// <summary> Creates a target machine for <paramref name="triple"/> using the optimization level from <paramref name="settings"/>. </summary>
    public static bool TryCreateTargetMachine(string triple, SettingsContext settings, out LLVMTargetMachineRef machine, out string? error)
    {
        error = null;
        machine = default;

        if (!LLVMTargetRef.TryGetTargetFromTriple(triple, out LLVMTargetRef target, out string targetError))
        {
            error = $"Could not resolve target '{triple}': {targetError}";
            return false;
        }

        machine = target.CreateTargetMachine(
            triple,
            "generic",
            string.Empty,
            ToLLVMCodeGenOptLevel(settings),
            LLVMRelocMode.LLVMRelocPIC,
            LLVMCodeModel.LLVMCodeModelDefault);

        if (machine.Handle == IntPtr.Zero)
        {
            error = $"Could not create target machine for '{triple}'.";
            return false;
        }

        return true;
    }

    /// <summary> Runs LLVM's optimization pipeline on <paramref name="module"/> according to <paramref name="settings"/>. </summary>
    public static unsafe bool TryOptimize(LLVMModuleRef module, LLVMTargetMachineRef machine, SettingsContext settings, out string? error)
    {
        error = null;
        string? pipeline = GetOptimizationPipeline(settings);

        if (pipeline is null)
            return true;

        using MarshaledString marshaledPipeline = new(pipeline);
        LLVMPassBuilderOptionsRef options = LLVMPassBuilderOptionsRef.Create();

        try
        {
            options.SetVerifyEach(true);

            LLVMErrorRef passError = LLVM.RunPasses(module, marshaledPipeline.Value, machine, options);

            if (passError.Handle == IntPtr.Zero)
                return true;

            error = $"Failed to optimize LLVM module: {SpanExtensions.AsString(LLVM.GetErrorMessage(passError))}";
            LLVM.ConsumeError(passError);
            return false;
        }
        finally
        {
            options.Dispose();
        }
    }

    private static string? GetOptimizationPipeline(SettingsContext settings) => settings.OptimizationLevel switch
    {
        OptimizationLevel.None => null,
        OptimizationLevel.Minimal => "default<O1>",
        OptimizationLevel.Default => "default<O2>",
        OptimizationLevel.Aggressive => "default<O3>",
        OptimizationLevel.Size => "default<Os>",
        OptimizationLevel.SizeAggressive => "default<Oz>",
        _ => null
    };

    /// <summary> Maps a Loom <see cref="SettingsContext"/> to LLVM's code generation optimization level. </summary>
    public static LLVMCodeGenOptLevel ToLLVMCodeGenOptLevel(SettingsContext settings) => settings.OptimizationLevel switch
    {
        OptimizationLevel.None => LLVMCodeGenOptLevel.LLVMCodeGenLevelNone,
        OptimizationLevel.Minimal => LLVMCodeGenOptLevel.LLVMCodeGenLevelLess,
        OptimizationLevel.Default => LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
        OptimizationLevel.Aggressive => LLVMCodeGenOptLevel.LLVMCodeGenLevelAggressive,
        OptimizationLevel.Size => LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
        OptimizationLevel.SizeAggressive => LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
        _ => LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault
    };

    /// <summary> Applies <paramref name="triple"/> and the target data layout to <paramref name="module"/>. </summary>
    public static void SetModuleTarget(LLVMModuleRef module, LLVMTargetMachineRef machine, string triple)
    {
        module.Target = triple;
        LLVMTargetDataRef dataLayout = machine.CreateTargetDataLayout();

        try
        {
            unsafe
            {
                sbyte* layout = LLVM.CopyStringRepOfTargetData(dataLayout);
                module.DataLayout = SpanExtensions.AsString(layout);
                LLVM.DisposeMessage(layout);
            }
        }
        finally
        {
            unsafe
            {
                LLVM.DisposeTargetData(dataLayout);
            }
        }
    }

    /// <summary> Emits <paramref name="module"/> to an object file at <paramref name="objectPath"/>. </summary>
    public static bool TryEmitObject(LLVMModuleRef module, LLVMTargetMachineRef machine, string objectPath, out string? error)
    {
        error = null;

        if (machine.TryEmitToFile(module, objectPath, LLVMCodeGenFileType.LLVMObjectFile, out string emitError))
            return true;

        error = emitError;
        return false;
    }

    /// <summary> Disposes <paramref name="machine"/>. </summary>
    public static unsafe void DisposeTargetMachine(LLVMTargetMachineRef machine) => LLVM.DisposeTargetMachine(machine);
}
