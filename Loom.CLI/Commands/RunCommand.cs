using Loom.Analyzer;
using Loom.CLI.JustInTime;
using Loom.Common;
using CommandLine;

namespace Loom.CLI.Commands;

[Verb("run")]
internal class RunCommand : Command
{
    [Option('p', "path")]
    public string Path { get; set; } = "./";

    [Option("opt-level")]
    public OptimizationLevel? OptimizationLevel { get; set; }

    [Option("debug-info")]
    public bool EmitDebugInfo { get; set; }

    /// <inheritdoc/>
    public override void Execute()
    {
        BuildCommand builder = new BuildCommand();
        builder.Path = Path;
        builder.OptimizationLevel = OptimizationLevel;
        builder.EmitDebugInfo = EmitDebugInfo;

        LoomProject? project = builder.Build(link: false);
        if (project == null)
            throw new Exception("Build Failed.");

        LLVMJITCompiler llvm = new LLVMJITCompiler();
        if (llvm.TryInitialize(project))
        {
            if (project.CompilationContext.AnalysisContext.EntryPoint == null)
                return;

            if (llvm.TryExecute(project.CompilationContext.AnalysisContext.EntryPoint!, out IJITResult? result))
            {
                if (result == null)
                    return;

                Console.WriteLine($"Result: {result.ToInt64()}");
            }
        }
    }
}
