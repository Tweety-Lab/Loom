using Loom.Analyzer;
using Loom.CLI.JustInTime;
using Loom.CLI.Linking;
using Loom.Common;
using Loom.Common.Diagnostics;
using CommandLine;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Loom.CLI.Commands;

[Verb("build")]
internal class BuildCommand : Command
{
    [Option('p', "path")]
    public string Path { get; set; } = "./";

    [Option('t', "target")]
    public string? Target { get; set; }

    [Option('o', "output")]
    public string? Output { get; set; }

    [Option("opt-level")]
    public OptimizationLevel? OptimizationLevel { get; set; }

    [Option("debug-info")]
    public bool EmitDebugInfo { get; set; }

    /// <inheritdoc/>
    public override void Execute()
    {
        LoomProject? output = Build();
        if (output == null)
            throw new Exception("Build Failed.");
    }

    public LoomProject? Build(bool link = true)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        string? lmprojPath = null;

        if (File.Exists(Path) && System.IO.Path.GetExtension(Path) == ".lmproj")
            lmprojPath = Path;
        else if (TryGetProjectInPath(Path, out lmprojPath) == false)
            throw new Exception("Could not find a *.lmproj file at the given path.");

        LoomProject project = new LoomProject(lmprojPath);
        project.CompilationContext.SettingsContext.OptimizationLevel = OptimizationLevel ?? project.CompilationContext.SettingsContext.OptimizationLevel;
        project.CompilationContext.SettingsContext.EmitDebugInfo = EmitDebugInfo || project.CompilationContext.SettingsContext.EmitDebugInfo;

        if (project.Build() != LoomProject.BuildResult.Success)
        {
            PrintDiagnostics(project.CompilationContext.DiagnosticContext);
            return null;
        }

        if (!link || project.CompilationContext.AnalysisContext.EntryPoint == null)
            return project;

        Linker linker = new(Target);
        string outputPath = Output is null ? System.IO.Path.Combine(project.ProjectDirectory, "bin", project.Name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)) : System.IO.Path.GetFullPath(Output);

        if (!linker.TryLink(project, outputPath, out string? error))
        {
            if (!string.IsNullOrWhiteSpace(error))
                Console.Error.WriteLine(error);

            return null;
        }

        stopwatch.Stop();
        Console.WriteLine($"Compiled {project.Name} for {linker.TargetTriple} in {stopwatch.ElapsedMilliseconds}ms");
        return project;
    }

    private static void PrintDiagnostics(DiagnosticContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            Console.ForegroundColor = diagnostic.Level switch
            {
                Diagnostic.DiagnosticLevel.Error => ConsoleColor.Red,
                Diagnostic.DiagnosticLevel.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.White
            };

            var position = diagnostic.Position is { } p ? $" ({p.Line}, {p.Column})" : string.Empty;

            Console.WriteLine($"[{diagnostic.Level}{position}] {diagnostic.Message}");
        }

        Console.ResetColor();
    }

    private static bool TryGetProjectInPath(string path, [NotNullWhen(true)] out string? lmprojPath)
    {
        lmprojPath = null;

        var directory = new DirectoryInfo(path);
        while (directory != null)
        {
            var project = directory.EnumerateFiles("*.lmproj", SearchOption.TopDirectoryOnly).FirstOrDefault();

            if (project != null)
            {
                lmprojPath = project.FullName;
                return true;
            }

            directory = directory.Parent;
        }

        return false;
    }
}
