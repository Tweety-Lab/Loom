using LLVMSharp.Interop;
using Loom.Analyzer;
using Loom.Analyzer.Symbols;
using Loom.LIR.Generation;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Loom.CLI;

/// <summary>
/// Links a <see cref="LoomProject"/> into a native output.
/// </summary>
public sealed class Linker
{
    /// <summary> The target triple this linker targets. </summary>
    public string TargetTriple { get; }

    /// <summary> Initializes a new instance of the <see cref="Linker"/> class. </summary>
    /// <param name="target"> The target triple to compile for, or <see langword="null"/> to use the host target. </param>
    public Linker(string? target = null) => TargetTriple = string.IsNullOrWhiteSpace(target) ? LLVMTarget.DefaultTargetTriple : target;

    /// <summary> Links <paramref name="project"/> into an executable at <paramref name="outputPath"/>. </summary>
    /// <returns> <see langword="true"/> if linking succeeded; otherwise, <see langword="false"/>. </returns>
    public bool TryLink(LoomProject project, string outputPath, out string? error)
    {
        error = null;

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

            string objectPath = Path.Combine(Path.GetTempPath(), $"{project.Name}-{Guid.NewGuid():N}{(OperatingSystem.IsWindows() ? ".obj" : ".o")}");

            try
            {
                if (!LLVMTarget.TryEmitObject(module, machine, objectPath, out error))
                    return false;

                return TryInvokePlatformLinker(objectPath, fullOutputPath, out error);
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

    private static bool TryInvokePlatformLinker(string objectPath, string outputPath, out string? error) => OperatingSystem.IsWindows() ? TryInvokeMsvcLinker(objectPath, outputPath, out error) : TryInvokeUnixLinker(objectPath, outputPath, out error);

    private static bool TryInvokeMsvcLinker(string objectPath, string outputPath, out string? error)
    {
        error = null;

        if (FindMsvcLinker() is not { } toolchain)
        {
            error = "Could not find the native MSVC linker.";
            return false;
        }

        ProcessStartInfo startInfo = new(toolchain.LinkerPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };

        startInfo.ArgumentList.Add("/NOLOGO");
        startInfo.ArgumentList.Add($"/OUT:{outputPath}");

        foreach (var libraryPath in toolchain.LibraryPaths)
            startInfo.ArgumentList.Add($"/LIBPATH:{libraryPath}");

        startInfo.ArgumentList.Add("libcmt.lib");
        startInfo.ArgumentList.Add("oldnames.lib");
        startInfo.ArgumentList.Add("kernel32.lib");
        startInfo.ArgumentList.Add(objectPath);

        return RunLinker(toolchain.LinkerPath, startInfo, out error);
    }

    private static bool TryInvokeUnixLinker(string objectPath, string outputPath, out string? error)
    {
        error = null;
        List<string> candidates = [];

        if (Environment.GetEnvironmentVariable("CC") is { Length: > 0 } cc)
            candidates.Add(cc);

        candidates.Add("cc");
        candidates.Add("gcc");

        foreach (var candidate in candidates.Distinct())
        {
            ProcessStartInfo startInfo = new(candidate)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false
            };

            startInfo.ArgumentList.Add(objectPath);
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add(outputPath);

            if (!TryRunProcess(startInfo, out int exitCode, out string standardOutput, out string standardError))
                continue;

            if (exitCode != 0)
            {
                string message = string.IsNullOrEmpty(standardError) ? standardOutput : standardError;
                error = string.IsNullOrEmpty(message) ? $"Linker '{candidate}' exited with code {exitCode}." : message;
                return false;
            }

            return true;
        }

        error = "Could not find a native linker.";
        return false;
    }

    private static bool RunLinker(string executable, ProcessStartInfo startInfo, out string? error)
    {
        error = null;

        if (!TryRunProcess(startInfo, out int exitCode, out string standardOutput, out string standardError))
        {
            error = $"Failed to start linker '{executable}': {standardError}";
            return false;
        }

        if (exitCode != 0)
        {
            string message = string.IsNullOrEmpty(standardError) ? standardOutput : standardError;
            error = string.IsNullOrEmpty(message) ? $"Linker '{executable}' exited with code {exitCode}." : message;
            return false;
        }

        return true;
    }

    private static (string LinkerPath, IEnumerable<string> LibraryPaths)? FindMsvcLinker()
    {
        string architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => "x64"
        };

        foreach (var msvcRoot in FindMsvcRoots())
        {
            string? linkerPath = FindLinkerUnder(msvcRoot, architecture);
            if (linkerPath == null)
                continue;

            List<string> libraryPaths = [];
            string msvcLibraryPath = Path.Combine(msvcRoot, "lib", architecture);
            if (Directory.Exists(msvcLibraryPath))
                libraryPaths.Add(msvcLibraryPath);

            libraryPaths.AddRange(FindWindowsSdkLibraryPaths(architecture));

            if (Environment.GetEnvironmentVariable("LIB") is { Length: > 0 } libraryEnvironment)
                libraryPaths.AddRange(libraryEnvironment.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Directory.Exists));

            return (linkerPath, libraryPaths.Distinct());
        }

        string? pathLinker = FindOnPath("link.exe");
        if (pathLinker != null)
        {
            List<string> libraryPaths = [];
            if (Environment.GetEnvironmentVariable("LIB") is { Length: > 0 } libraryEnvironment)
                libraryPaths.AddRange(libraryEnvironment.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Directory.Exists));

            return (pathLinker, libraryPaths);
        }

        return null;
    }

    private static string? FindOnPath(string executable)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
            return null;

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(directory, executable);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static IEnumerable<string> FindMsvcRoots()
    {
        if (Environment.GetEnvironmentVariable("VCToolsInstallDir") is { Length: > 0 } toolsDirectory && Directory.Exists(toolsDirectory))
            yield return toolsDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        string? vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (File.Exists(vswhere))
        {
            ProcessStartInfo startInfo = new(vswhere)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };

            startInfo.ArgumentList.Add("-latest");
            startInfo.ArgumentList.Add("-products");
            startInfo.ArgumentList.Add("*");
            startInfo.ArgumentList.Add("-requires");
            startInfo.ArgumentList.Add("Microsoft.VisualStudio.Component.VC.Tools.x86.x64");
            startInfo.ArgumentList.Add("-property");
            startInfo.ArgumentList.Add("installationPath");

            if (TryRunProcess(startInfo, out int exitCode, out string output, out _) && exitCode == 0)
            {
                string? installationPath = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
                if (!string.IsNullOrEmpty(installationPath))
                {
                    string msvcBase = Path.Combine(installationPath, "VC", "Tools", "MSVC");
                    if (Directory.Exists(msvcBase))
                    {
                        foreach (var version in Directory.EnumerateDirectories(msvcBase).OrderByDescending(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
                            yield return version;
                    }
                }
            }
        }
    }

    private static string? FindLinkerUnder(string msvcRoot, string architecture)
    {
        string binPath = Path.Combine(msvcRoot, "bin");
        if (!Directory.Exists(binPath))
            return null;

        foreach (var host in Directory.EnumerateDirectories(binPath, "Host*").OrderByDescending(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            string candidate = Path.Combine(host, architecture, "link.exe");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static IEnumerable<string> FindWindowsSdkLibraryPaths(string architecture)
    {
        string sdkBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "Lib");
        if (!Directory.Exists(sdkBase))
            yield break;

        var versions = Directory.EnumerateDirectories(sdkBase)
            .OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out var version) ? version : new Version(0, 0));

        foreach (var version in versions)
        {
            string ucrt = Path.Combine(version, "ucrt", architecture);
            string um = Path.Combine(version, "um", architecture);

            if (!Directory.Exists(ucrt) || !Directory.Exists(um))
                continue;

            yield return ucrt;
            yield return um;
            yield break;
        }
    }

    private static bool TryRunProcess(ProcessStartInfo startInfo, out int exitCode, out string standardOutput, out string standardError)
    {
        exitCode = -1;
        standardOutput = string.Empty;
        standardError = string.Empty;

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process == null)
            {
                standardError = "Process could not be started.";
                return false;
            }

            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();

            process.WaitForExit();

            exitCode = process.ExitCode;
            standardOutput = outputTask.GetAwaiter().GetResult().Trim();
            standardError = errorTask.GetAwaiter().GetResult().Trim();
            return true;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            standardError = exception.Message;
            return false;
        }
    }
}