using LLVMSharp.Interop;
using Loom.Analyzer;
using Loom.Analyzer.Symbols;
using Loom.Common;
using Loom.LIR.Generation;
using System.Diagnostics;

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

        if (!TryGetLldFlavor(TargetTriple, out string flavor, out error))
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

            string objectPath = Path.Combine(Path.GetTempPath(), $"{project.Name}-{Guid.NewGuid():N}{(flavor == "link" ? ".obj" : ".o")}");

            try
            {
                if (!LLVMTarget.TryEmitObject(module, machine, objectPath, out error))
                    return false;

                return TryInvokeLld(flavor, objectPath, fullOutputPath, out error);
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

    private bool TryInvokeLld(string flavor, string objectPath, string outputPath, out string? error)
    {
        error = null;

        if (!TryGetLldPath(out string? lldPath, out error))
            return false;

        Console.WriteLine($"Linking with {Path.GetFileNameWithoutExtension(lldPath)} for {TargetTriple}...");

        ProcessStartInfo startInfo = new(lldPath!)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };

        startInfo.ArgumentList.Add("-flavor");
        startInfo.ArgumentList.Add(flavor);

        bool argumentsAdded = flavor switch
        {
            "link" => TryAddCoffLinkerArguments(startInfo, objectPath, outputPath, out error),
            "gnu" => TryAddGnuLinkerArguments(startInfo, objectPath, outputPath, out error),
            "darwin" => TryAddDarwinLinkerArguments(startInfo, objectPath, outputPath, out error),
            "wasm" => TryAddWasmLinkerArguments(startInfo, objectPath, outputPath, out error),
            _ => throw new InvalidOperationException($"Unknown LLD flavor '{flavor}'.")
        };

        if (!argumentsAdded)
            return false;

        return RunLinker(lldPath!, startInfo, out error);
    }

    private static bool TryGetLldPath(out string? path, out string? error)
    {
        string fileName = OperatingSystem.IsWindows() ? "lld-link.exe" : "lld-link";
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "tools", fileName),
            Path.Combine(AppContext.BaseDirectory, fileName)
        ];

        path = candidates.FirstOrDefault(File.Exists);

        if (path is not null)
        {
            error = null;
            return true;
        }

        error = $"Could not find the bundled LLD linker '{fileName}'. Expected it at '{candidates[0]}'.";
        return false;
    }

    private static bool TryGetLldFlavor(string targetTriple, out string flavor, out string? error)
    {
        error = null;

        if (targetTriple.StartsWith("wasm", StringComparison.OrdinalIgnoreCase))
        {
            flavor = "wasm";
            return true;
        }

        if (targetTriple.Contains("windows", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("msvc", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("mingw", StringComparison.OrdinalIgnoreCase))
        {
            flavor = "link";
            return true;
        }

        if (targetTriple.Contains("darwin", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("apple", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("macos", StringComparison.OrdinalIgnoreCase))
        {
            flavor = "darwin";
            return true;
        }

        if (targetTriple.Contains("linux", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("gnu", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("musl", StringComparison.OrdinalIgnoreCase) ||
            targetTriple.Contains("freebsd", StringComparison.OrdinalIgnoreCase))
        {
            flavor = "gnu";
            return true;
        }

        flavor = string.Empty;
        error = $"Unsupported linker target '{targetTriple}'.";
        return false;
    }

    private static string GetTripleArchitecture(string targetTriple) =>
        targetTriple.Split('-', 2, StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();

    private bool TryAddCoffLinkerArguments(ProcessStartInfo startInfo, string objectPath, string outputPath, out string? error)
    {
        error = null;
        string? architecture = GetTripleArchitecture(TargetTriple) switch
        {
            "x86_64" or "amd64" or "x64" => "x64",
            "i386" or "i686" or "x86" => "x86",
            "aarch64" or "arm64" => "arm64",
            "arm" or "armv7" or "armv7a" => "arm",
            _ => null
        };

        if (architecture is null)
        {
            error = $"Unsupported Windows architecture in target '{TargetTriple}'.";
            return false;
        }

        List<string> libraryPaths = FindCoffLibraryPaths(architecture);

        if (libraryPaths.Count == 0)
        {
            error = $"Could not find MSVC or Windows SDK libraries for architecture '{architecture}'. Install the Visual C++ tools or set the LIB environment variable.";
            return false;
        }

        startInfo.ArgumentList.Add("/NOLOGO");
        startInfo.ArgumentList.Add($"/OUT:{outputPath}");
        startInfo.ArgumentList.Add($"/MACHINE:{architecture}");

        foreach (var libraryPath in libraryPaths)
            startInfo.ArgumentList.Add($"/LIBPATH:{libraryPath}");

        startInfo.ArgumentList.Add("libcmt.lib");
        startInfo.ArgumentList.Add("oldnames.lib");
        startInfo.ArgumentList.Add("kernel32.lib");
        startInfo.ArgumentList.Add(objectPath);

        return true;
    }

    private static List<string> FindCoffLibraryPaths(string architecture)
    {
        List<string> libraryPaths = [];

        foreach (var msvcRoot in FindMsvcRoots())
        {
            string msvcLibraryPath = Path.Combine(msvcRoot, "lib", architecture);

            if (!Directory.Exists(msvcLibraryPath))
                continue;

            libraryPaths.Add(msvcLibraryPath);
            break;
        }

        libraryPaths.AddRange(FindWindowsSdkLibraryPaths(architecture));

        if (Environment.GetEnvironmentVariable("LIB") is { Length: > 0 } libraryEnvironment)
            libraryPaths.AddRange(libraryEnvironment.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Directory.Exists));

        return libraryPaths.Distinct().ToList();
    }

    private bool TryAddGnuLinkerArguments(ProcessStartInfo startInfo, string objectPath, string outputPath, out string? error)
    {
        error = null;
        string architecture = GetTripleArchitecture(TargetTriple);
        List<string> searchPaths = GetUnixLibrarySearchPaths(architecture);
        string? crt1 = FindCrtStartupFile(searchPaths, out bool usePie);

        if (crt1 is null)
        {
            error = $"Could not find C runtime startup files for target '{TargetTriple}'.";
            return false;
        }

        string? crti = FindFile(searchPaths, "crti.o");
        string? crtn = FindFile(searchPaths, "crtn.o");

        if (crti is null || crtn is null)
        {
            error = $"Could not find C runtime startup files (crti.o/crtn.o) for target '{TargetTriple}'.";
            return false;
        }

        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(outputPath);

        if (usePie)
            startInfo.ArgumentList.Add("-pie");

        startInfo.ArgumentList.Add(objectPath);
        startInfo.ArgumentList.Add(crt1);
        startInfo.ArgumentList.Add(crti);

        foreach (var searchPath in searchPaths)
            startInfo.ArgumentList.Add($"-L{searchPath}");

        startInfo.ArgumentList.Add("-lc");

        if (FindDynamicLinker(architecture, searchPaths) is { } dynamicLinker)
        {
            startInfo.ArgumentList.Add("-dynamic-linker");
            startInfo.ArgumentList.Add(dynamicLinker);
        }

        startInfo.ArgumentList.Add(crtn);

        return true;
    }

    private bool TryAddDarwinLinkerArguments(ProcessStartInfo startInfo, string objectPath, string outputPath, out string? error)
    {
        error = null;
        string? architecture = GetTripleArchitecture(TargetTriple) switch
        {
            "x86_64" or "amd64" or "x64" => "x86_64",
            "aarch64" or "arm64" => "arm64",
            "i386" or "i686" or "x86" => "i386",
            _ => null
        };

        if (architecture is null)
        {
            error = $"Unsupported Darwin architecture in target '{TargetTriple}'.";
            return false;
        }

        string? sdkPath = FindMacSdkPath();

        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(outputPath);
        startInfo.ArgumentList.Add("-arch");
        startInfo.ArgumentList.Add(architecture);
        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add("_main");
        startInfo.ArgumentList.Add(objectPath);

        if (sdkPath is not null)
        {
            startInfo.ArgumentList.Add("-syslibroot");
            startInfo.ArgumentList.Add(sdkPath);
            startInfo.ArgumentList.Add("-L");
            startInfo.ArgumentList.Add(Path.Combine(sdkPath, "usr", "lib"));
            startInfo.ArgumentList.Add("-platform_version");
            startInfo.ArgumentList.Add("macos");
            startInfo.ArgumentList.Add("11.0");
            startInfo.ArgumentList.Add("11.0");
        }
        else
        {
            startInfo.ArgumentList.Add("-L");
            startInfo.ArgumentList.Add("/usr/lib");
        }

        startInfo.ArgumentList.Add("-lSystem");
        return true;
    }

    private static bool TryAddWasmLinkerArguments(ProcessStartInfo startInfo, string objectPath, string outputPath, out string? error)
    {
        error = null;
        startInfo.ArgumentList.Add("--no-entry");
        startInfo.ArgumentList.Add("--allow-undefined");
        startInfo.ArgumentList.Add("--export-all");
        startInfo.ArgumentList.Add("--export-memory");
        startInfo.ArgumentList.Add("--no-gc-sections");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(outputPath);
        startInfo.ArgumentList.Add(objectPath);
        return true;
    }

    private static List<string> GetUnixLibrarySearchPaths(string architecture)
    {
        List<string> searchPaths = [];

        if (Environment.GetEnvironmentVariable("LIBRARY_PATH") is { Length: > 0 } libraryPath)
            searchPaths.AddRange(libraryPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        string? multiarch = architecture switch
        {
            "x86_64" or "amd64" or "x64" => "x86_64-linux-gnu",
            "aarch64" or "arm64" => "aarch64-linux-gnu",
            "i386" or "i686" or "x86" => "i386-linux-gnu",
            "arm" or "armv7" or "armv7a" => "arm-linux-gnueabihf",
            "riscv64" => "riscv64-linux-gnu",
            _ => null
        };

        if (multiarch is not null)
        {
            searchPaths.Add($"/usr/lib/{multiarch}");
            searchPaths.Add($"/lib/{multiarch}");
        }

        searchPaths.Add("/usr/lib64");
        searchPaths.Add("/usr/lib");
        searchPaths.Add("/lib64");
        searchPaths.Add("/lib");

        return searchPaths.Distinct().Where(Directory.Exists).ToList();
    }

    private static string? FindCrtStartupFile(IEnumerable<string> searchPaths, out bool usePie)
    {
        usePie = false;

        if (FindFile(searchPaths, "crt1.o") is { } crt1)
            return crt1;

        if (FindFile(searchPaths, "Scrt1.o") is { } scrt1)
        {
            usePie = true;
            return scrt1;
        }

        return null;
    }

    private static string? FindFile(IEnumerable<string> searchPaths, string fileName)
    {
        foreach (var searchPath in searchPaths)
        {
            string candidate = Path.Combine(searchPath, fileName);

            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string? FindDynamicLinker(string architecture, IEnumerable<string> searchPaths)
    {
        string[] candidates = architecture switch
        {
            "x86_64" or "amd64" or "x64" => ["ld-linux-x86-64.so.2"],
            "aarch64" or "arm64" => ["ld-linux-aarch64.so.1"],
            "i386" or "i686" or "x86" => ["ld-linux.so.2"],
            "arm" or "armv7" or "armv7a" => ["ld-linux-armhf.so.3", "ld-linux.so.3"],
            "riscv64" => ["ld-linux-riscv64-lp64d.so.1"],
            _ => []
        };

        foreach (var candidate in candidates)
        {
            if (FindFile(searchPaths, candidate) is { } path)
                return path;
        }

        return null;
    }

    private static string? FindMacSdkPath()
    {
        if (Environment.GetEnvironmentVariable("SDKROOT") is { Length: > 0 } sdkRoot && Directory.Exists(sdkRoot))
            return sdkRoot;

        if (OperatingSystem.IsMacOS())
        {
            ProcessStartInfo startInfo = new("xcrun")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };

            startInfo.ArgumentList.Add("--sdk");
            startInfo.ArgumentList.Add("macosx");
            startInfo.ArgumentList.Add("--show-sdk-path");

            if (TryRunProcess(startInfo, out int exitCode, out string output, out _) && exitCode == 0 && Directory.Exists(output))
                return output;
        }

        string[] candidates =
        [
            "/Applications/Xcode.app/Contents/Developer/Platforms/MacOSX.platform/Developer/SDKs/MacOSX.sdk",
            "/Library/Developer/CommandLineTools/SDKs/MacOSX.sdk"
        ];

        return candidates.FirstOrDefault(Directory.Exists);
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