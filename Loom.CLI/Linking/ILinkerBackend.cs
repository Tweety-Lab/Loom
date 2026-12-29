namespace Loom.CLI.Linking;

internal interface ILinkerBackend
{
    /// <summary> Links <paramref name="objectPath"/> into <paramref name="outputPath"/>. </summary>
    bool TryLink(string targetTriple, string objectPath, string outputPath, out string? error);
}
