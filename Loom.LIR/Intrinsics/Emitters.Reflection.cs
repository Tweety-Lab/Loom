using Loom.LIR.Metadata;
using Loom.LIR.Objects;

namespace Loom.LIR.Intrinsics;

[IntrinsicEmitter("Standard::Reflection::Assembly::get.Current")]
internal sealed class CurrentAssemblyEmitter : IIntrinsicEmitter
{
    /// <inheritdoc />
    public void EmitInto(LIRFunction function, LIRCompilationUnit unit)
    {
        var generator = function.LIRGenerator!;
        var assembly = unit.GetTypeDeclaration("Standard::Reflection::Assembly")!;
        var nameMetadata = unit.Metadata[MetadataType.Assembly].Single(value => value.Name == ".assembly.name");
        var characters = (LIRConstantArrayValue)nameMetadata.Initializer;

        var constructor = unit.AllFunctions.Single(method => method.Name.StartsWith("Standard::Reflection::Assembly::.ctor", StringComparison.Ordinal) && method.Type.Parameters.Length == 2);
        var sliceType = constructor.Type.Parameters[1].Type;
        var sliceLayout = unit.TypeDeclarations.Single(type => (type.Name == "Standard::Memory::Slice" || type.Name == "Standard::Memory::Slice`1") && type.TypeParameters.Count == 1);

        var slice = generator.EmitAlloca(sliceType);
        generator.EmitStore(generator.EmitPtrToInt(nameMetadata), generator.EmitGetField(slice, sliceLayout.Fields.Single(field => field.Name == "pointer")));
        generator.EmitStore(new LIRConstantIntValue(characters.Elements.Count), generator.EmitGetField(slice, sliceLayout.Fields.Single(field => field.Name == "Length.field")));

        var instance = generator.EmitAlloca(assembly.Type);
        generator.EmitCallInstanced(constructor, instance, generator.EmitLoad(slice));
        generator.EmitReturn(generator.EmitLoad(instance));
    }
}