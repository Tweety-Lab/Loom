using LLVMSharp.Interop;
using Loom.Analyzer;
using Loom.Analyzer.Symbols;
using Loom.LIR.Generation;

namespace Loom.CLI.Linking;

/// <summary>
/// Links a <see cref="LoomProject"/> into a native output.
/// </summary>
public sealed class Linker
{
    /// <summary> The linker backends available to this linker, sorted by <see cref="ILinkerBackend.Order"/>. </summary>
    internal IReadOnlyList<ILinkerBackend> Backends => backends;

    /// <summary> The target triple this linker targets. </summary>
    public string TargetTriple { get; }

    /// <summary> The file extension for binaries produced for <see cref="TargetTriple"/>. </summary>
    public string OutputExtension { get; }

    private readonly List<ILinkerBackend> backends = [ new LLDLinkerBackend() ];

    /// <summary> Initializes a new instance of the <see cref="Linker"/> class. </summary>
    /// <param name="target"> The target triple to compile for, or <see langword="null"/> to use the host target. </param>
    public Linker(string? target = null)
    {
        TargetTriple = string.IsNullOrWhiteSpace(target) ? LLVMTarget.DefaultTargetTriple : target;
        OutputExtension = GetOutputExtension(TargetTriple);
    }

    /// <summary> Links <paramref name="project"/> into an executable at <paramref name="outputPath"/>. </summary>
    /// <returns> <see langword="true"/> if linking succeeded; otherwise, <see langword="false"/>. </returns>
    public bool TryLink(LoomProject project, string outputPath, out string? error)
    {
        error = null;

        if (backends.Count == 0)
        {
            error = $"No linker backend supports target '{TargetTriple}'.";
            return false;
        }

        if (!LLVMTarget.TryInitialize(TargetTriple, out error))
            return false;

        if (!LLVMTarget.TryCreateTargetMachine(TargetTriple, project.CompilationContext.SettingsContext, out LLVMTargetMachineRef machine, out error))
            return false;

        try
        {
            if (!LLVMTarget.TryTranslate(project, machine, out LLVMModuleRef module, out error))
                return false;

            using var ownedModule = module;

            LLVMTarget.SetModuleTarget(module, machine, TargetTriple);

            if (!TryAddEntryPoint(project, module, out error))
                return false;

            if (!LLVMTarget.TryOptimize(module, machine, project.CompilationContext.SettingsContext, out error))
                return false;

            if (!LLVMTarget.TryVerify(module, out error))
                return false;

            string fullOutputPath = Path.GetFullPath(outputPath);
            string? outputDirectory = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            string objectPath = Path.Combine(Path.GetTempPath(), $"{project.Name}-{Guid.NewGuid():N}{GetObjectExtension(TargetTriple)}");

            try
            {
                if (!LLVMTarget.TryEmitObject(module, machine, objectPath, out error))
                    return false;

                return TryInvokeBackends(backends, objectPath, fullOutputPath, out error);
            }
            finally
            {
                if (File.Exists(objectPath))
                    File.Delete(objectPath);
            }
        }
        finally
        {
            LLVMTarget.DisposeTargetMachine(machine);
        }
    }

    private bool TryInvokeBackends(IEnumerable<ILinkerBackend> candidates, string objectPath, string outputPath, out string? error)
    {
        List<string> errors = [];

        foreach (var backend in candidates)
        {
            if (backend.TryLink(TargetTriple, objectPath, outputPath, out string? backendError))
            {
                error = null;
                return true;
            }

            if (!string.IsNullOrWhiteSpace(backendError))
                errors.Add(backendError);
        }

        error = errors.Count switch
        {
            0 => $"No linker backend could link for target '{TargetTriple}'.",
            1 => errors[0],
            _ => string.Join(Environment.NewLine, errors)
        };

        return false;
    }

    private static string GetOutputExtension(string targetTriple)
    {
        if (targetTriple.StartsWith("wasm", StringComparison.OrdinalIgnoreCase))
            return ".wasm";

        if (targetTriple.Contains("windows", StringComparison.OrdinalIgnoreCase) || targetTriple.Contains("msvc", StringComparison.OrdinalIgnoreCase) || targetTriple.Contains("mingw", StringComparison.OrdinalIgnoreCase))
        {
            return ".exe";
        }

        return string.Empty;
    }

    private static string GetObjectExtension(string targetTriple) =>
        targetTriple.Contains("windows", StringComparison.OrdinalIgnoreCase) ||
        targetTriple.Contains("msvc", StringComparison.OrdinalIgnoreCase) ||
        targetTriple.Contains("mingw", StringComparison.OrdinalIgnoreCase) ? ".obj" : ".o";

    private static bool TryAddEntryPoint(LoomProject project, LLVMModuleRef module, out string? error)
    {
        error = null;

        if (project.CompilationContext.AnalysisContext.EntryPoint is not { } entryPoint)
        {
            error = "The project does not declare an entry point.";
            return false;
        }

        if (entryPoint.Parameters.Count != 0)
        {
            error = "The entry point must not declare parameters.";
            return false;
        }

        bool returnsValue = entryPoint.ReturnType?.KnownType == TypeSymbol.DefaultType.I32;
        bool returnsVoid = entryPoint.ReturnType?.KnownType == TypeSymbol.DefaultType.Void;

        if (!returnsValue && !returnsVoid)
        {
            error = "The entry point must return 'i32' or 'void'.";
            return false;
        }

        string name = LinkageNameResolver.LinkageName(entryPoint);
        LLVMValueRef entry = module.GetNamedFunction(name);

        if (entry.Handle == IntPtr.Zero)
        {
            error = $"Could not find entry point function '{name}'.";
            return false;
        }

        if (module.GetNamedFunction("main").Handle != IntPtr.Zero)
            return true;

        LLVMValueRef main = module.AddFunction("main", LLVMTypeRef.CreateFunction(LLVMTypeRef.Int32, []));
        LLVMBasicBlockRef body = main.AppendBasicBlock("entry");
        LLVMBuilderRef builder = module.Context.CreateBuilder();
        builder.PositionAtEnd(body);

        LLVMTypeRef entryType;

        unsafe
        {
            entryType = LLVM.GlobalGetValueType(entry);
        }

        if (returnsValue)
        {
            LLVMValueRef result = builder.BuildCall2(entryType, entry, Array.Empty<LLVMValueRef>(), "result");
            builder.BuildRet(result);
        }
        else
        {
            builder.BuildCall2(entryType, entry, Array.Empty<LLVMValueRef>(), string.Empty);
            builder.BuildRet(LLVMValueRef.CreateConstInt(LLVMTypeRef.Int32, 0));
        }

        return true;
    }
}
