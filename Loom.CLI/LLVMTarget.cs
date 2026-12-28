using LLVMSharp.Interop;
using Loom.CodeGen.LLVM;
using Loom.Common;
using Loom.LIR;
using Loom.LIR.Objects;
using System.Runtime.InteropServices;

namespace Loom.CLI;

internal static class LLVMTarget
{
    /// <summary> The default target triple for the host platform. </summary>
    public static string DefaultTargetTriple
    {
        get
        {
            unsafe
            {
                return Marshal.PtrToStringUTF8((IntPtr)LLVM.GetDefaultTargetTriple()) ?? string.Empty;
            }
        }
    }

    /// <summary> Initializes the native LLVM target and assembly components. </summary>
    /// <returns> <see langword="true"/> if initialization succeeded; otherwise, <see langword="false"/>. </returns>
    public static bool TryInitialize(out string? error)
    {
        error = null;

        if (LLVM.InitializeNativeTarget() != 0)
        {
            error = "Failed to initialize the LLVM native target.";
            return false;
        }

        if (LLVM.InitializeNativeAsmPrinter() != 0)
        {
            error = "Failed to initialize the LLVM native assembly printer.";
            return false;
        }

        if (LLVM.InitializeNativeAsmParser() != 0)
        {
            error = "Failed to initialize the LLVM native assembly parser.";
            return false;
        }

        return true;
    }

    /// <summary> Translates <paramref name="unit"/> into an LLVM module. </summary>
    public static LLVMModuleRef Translate(LIRCompilationUnit unit)
    {
        LLVMTranslatorPass translator = new();
        translator.Run(unit);
        return translator.Result;
    }

    /// <summary> Translates all compilation units of <paramref name="project"/> into one LLVM module. </summary>
    public static bool TryTranslate(LoomProject project, out LLVMModuleRef module, out string? error)
    {
        error = null;
        module = default;
        bool hasModule = false;

        foreach (var unit in project.CompilationContext.CompilationUnits)
        {
            LLVMModuleRef translated = Translate(unit);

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

        return hasModule;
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
            ToLLVMCodeGenOptLevel(settings.OptimizationLevel),
            LLVMRelocMode.LLVMRelocPIC,
            LLVMCodeModel.LLVMCodeModelDefault);

        if (machine.Handle == IntPtr.Zero)
        {
            error = $"Could not create target machine for '{triple}'.";
            return false;
        }

        return true;
    }

    /// <summary> Maps a Loom <see cref="OptimizationLevel"/> to LLVM's code generation optimization level. </summary>
    public static LLVMCodeGenOptLevel ToLLVMCodeGenOptLevel(OptimizationLevel level) => level switch
    {
        OptimizationLevel.None => LLVMCodeGenOptLevel.LLVMCodeGenLevelNone,
        OptimizationLevel.Minimal => LLVMCodeGenOptLevel.LLVMCodeGenLevelLess,
        OptimizationLevel.Default => LLVMCodeGenOptLevel.LLVMCodeGenLevelDefault,
        OptimizationLevel.Aggressive => LLVMCodeGenOptLevel.LLVMCodeGenLevelAggressive,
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
                module.DataLayout = Marshal.PtrToStringUTF8((IntPtr)LLVM.CopyStringRepOfTargetData(dataLayout)) ?? string.Empty;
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
