using Loom.LIR.Objects;

namespace Loom.LIR.Intrinsics;

[IntrinsicEmitter("Standard::Function::Invoke")]
internal sealed class FunctionInvokeEmitter : IIntrinsicEmitter
{
    /// <inheritdoc/>
    public void EmitInto(LIRFunction function, LIRCompilationUnit unit)
    {
        // Dumb
        var declaration = unit.TypeDeclarations.Single(type => (type.Name == "Standard::Function" || type.Name == $"Standard::Function`{function.Type.Parameters.Length}") && type.TypeParameters.Count == function.Type.Parameters.Length);
        var generator = function.LIRGenerator!;
        var self = function.ParameterValues[0];
        var address = generator.EmitLoad(generator.EmitGetField(self, declaration.Fields.Single(field => field.Name == "pointer")));
        var parameters = function.Type.Parameters.Skip(1).ToArray();
        var signature = new LIRFunctionType(function.Type.ReturnType, parameters, []);
        var target = generator.EmitIntToPtr(address, new LIRPointerType(signature));

        var result = generator.EmitCall(target, function.ParameterValues.Skip(1).ToArray());
        if (function.Type.ReturnType == LIRType.Void)
            generator.EmitReturn();
        else
            generator.EmitReturn(result);
    }
}