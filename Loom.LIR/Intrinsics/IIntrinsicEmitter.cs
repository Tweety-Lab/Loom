
using Loom.Analyzer.Symbols;
using Loom.Common.Reflection;
using Loom.LIR.Objects;
using System.Reflection;

namespace Loom.LIR.Intrinsics;

/// <summary>
/// Marks a class as an intrinsic emitter.
/// </summary>
/// <remarks>
/// An intrinsic emitter is a class that can be used to programmatically fill in the body of a specific function.
/// </remarks>
internal interface IIntrinsicEmitter
{ 
    /// <summary> All registered intrinsic emitters. </summary>
    public static List<IIntrinsicEmitter> Emitters { get; } = LoomReflection.InstansiateAllWithAttribute<IntrinsicEmitterAttribute>(Assembly.GetExecutingAssembly()).Cast<IIntrinsicEmitter>().ToList();

    /// <summary> Emit the intrinsic into the body of the given function. </summary>
    void EmitInto(LIRFunction function, LIRCompilationUnit unit);

    /// <summary> Checks if the given method has an intrinsic emitter. </summary>
    public static bool HasIntrinsicEmitter(MethodSymbol method) => Emitters.Any(emitter => Matches(emitter.GetType().GetCustomAttribute<IntrinsicEmitterAttribute>()?.FullyQualifiedName, method.OriginalDefinition.FullyQualifiedName));

    /// <summary> Emits the intrinsic into the body of the given function. </summary>
    /// <returns> <see langword="true"/> if the intrinsic was emitted, <see langword="false"/> otherwise. </returns>
    public static bool TryEmitIntrinsic(MethodSymbol method, LIRFunction target, LIRCompilationUnit unit)
    {
        foreach (var emitter in Emitters)
        {
            IntrinsicEmitterAttribute? emitterAttribute = emitter.GetType().GetCustomAttribute<IntrinsicEmitterAttribute>();

            if (!Matches(emitterAttribute?.FullyQualifiedName, method.OriginalDefinition.FullyQualifiedName))
                continue;

            target.StartBody();
            emitter.EmitInto(target, unit);

            return true;
        }

        return false;
    }

    private static bool Matches(string? intrinsicName, string methodName) => intrinsicName != null && NormalizeArity(intrinsicName) == NormalizeArity(methodName);

    private static string NormalizeArity(string fullyQualifiedName) => string.Join("::", fullyQualifiedName.Split("::").Select(part =>
    {
        var aritySeparator = part.LastIndexOf('`');
        return aritySeparator >= 0 && part[(aritySeparator + 1)..].All(char.IsDigit) ? part[..aritySeparator] : part;
    }));
}
