namespace Loom.Common;

/// <summary>
/// How aggressively the compiler should optimize the generated code.
/// </summary>
public enum OptimizationLevel
{
    /// <summary> No optimization. </summary>
    None = 0,

    /// <summary> Basic optimizations that have a low cost to compile. </summary>
    Minimal = 1,

    /// <summary> Standard optimizations. </summary>
    Default = 2,

    /// <summary> Aggressive optimizations that may increase compile time and code size. </summary>
    Aggressive = 3,

    /// <summary> Optimize generated code for size. </summary>
    Size = 4,

    /// <summary> Aggressively optimize generated code for size. </summary>
    SizeAggressive = 5
}

/// <summary>
/// Holds settings that control how a Loom compilation is performed.
/// </summary>
public class SettingsContext
{
    /// <summary> The optimization level to compile with. </summary>
    public OptimizationLevel OptimizationLevel { get; set; } = OptimizationLevel.None;

    /// <summary> Whether debug information should be emitted. </summary>
    public bool EmitDebugInfo { get; set; }
}