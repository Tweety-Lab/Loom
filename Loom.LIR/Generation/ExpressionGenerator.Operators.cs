using Loom.Analyzer;
using Loom.Analyzer.Symbols;
using Loom.LIR.Objects;
using Loom.Parser.AST.Rules.Default;

namespace Loom.LIR.Generation;

internal partial class ExpressionGenerator
{
    /// <summary> Emits an assignment to a property through its set accessor, or its backing field when it has none. </summary>
    public void EmitAssignment(AssignmentStatementNode node)
    {
        if (ResolveProperty(node.Target) is { } property)
        {
            EmitPropertySet(property, node.Target, node.Value);
            return;
        }

        var address = EmitStorage(node.Target);

        if (context.AnalysisContext.ExpressionTypes.TryGetValue(node.Target, out var targetType) && targetType is ArrayTypeSymbol)
        {
            Initialize(address, node.Value, targetType);
            return;
        }

        Generator.EmitStore(EmitValue(node.Value, context.AnalysisContext.ExpressionTypes[node.Target]), address);
    }

    public LIRValue EmitSizeOf(SizeOfExpressionNode node)
    {
        TypeSymbol? type = (TypeSymbol?)context.AnalysisContext.GetSymbol(node.Type).Symbol;

        if (type == null)
            throw new Exception($"Could not resolve size of type {node.Type}.");

        return Generator.EmitSizeOf(ASTGenerator.ConvertType(type, substitution));
    }

    private static int IntegerRank(LIRType type) => type switch
    {
        LIRByteType => 8,
        LIRIntType integer => integer.Bits,
        LIRIntPtrType => 64,
        LIRCharType => 32,
        _ => 0
    };

    private static bool IsUnsignedIntegerType(LIRType type) => type is LIRByteType || type is LIRIntType { Signed: false };

    private static LIRType SelectCommonIntegerType(LIRType left, LIRType right)
    {
        int leftRank = IntegerRank(left);
        int rightRank = IntegerRank(right);

        if (leftRank != rightRank)
            return leftRank > rightRank ? left : right;

        bool leftUnsigned = IsUnsignedIntegerType(left);
        bool rightUnsigned = IsUnsignedIntegerType(right);

        if (leftUnsigned != rightUnsigned)
            return leftUnsigned ? left : right;

        return left;
    }

    private LIRValue EmitIncrement(IncrementExpressionNode node)
    {
        if (ResolveProperty(node.Target) is { } property)
        {
            var self = EmitPropertySelf(property, node.Target);
            var oldPropertyValue = EmitPropertyGet(property, node.Target, self);
            var newPropertyValue = ApplyDelta(oldPropertyValue, node.Operator);

            EmitPropertySet(property, node.Target, self, newPropertyValue);

            return node.IsPrefix ? newPropertyValue : oldPropertyValue;
        }

        var address = EmitStorage(node.Target);
        var oldValue = Generator.EmitLoad(address);
        var newValue = ApplyDelta(oldValue, node.Operator);

        Generator.EmitStore(newValue, address);

        return node.IsPrefix ? newValue : oldValue;
    }

    private LIRValue ApplyDelta(LIRValue value, Parser.Tokenizer.Token op)
    {
        var one = Generator.EmitConvert(new LIRConstantIntValue(1), value.Type);

        return op.Type == Parser.Tokenizer.Token.TokenType.PlusPlus ? Generator.EmitAdd(value, one) : Generator.EmitSub(value, one);
    }

    private static LIRType SelectCommonNumericType(LIRType left, LIRType right)
    {
        if (left is LIRFloatType || right is LIRFloatType)
        {
            if (left is LIRFloatType { Bits: >= 64 } || right is LIRFloatType { Bits: >= 64 })
                return left is LIRFloatType { Bits: >= 64 } ? left : right;

            return left is LIRFloatType ? left : right;
        }

        return SelectCommonIntegerType(left, right);
    }

    private LIRValue EmitUnary(UnaryExpressionNode node)
    {
        if (node.Operator.Type != Parser.Tokenizer.Token.TokenType.Minus)
            throw new Exception($"Unhandled unary operator: {node.Operator.Text}");

        var operand = Emit(node.Operand);

        if (operand.Type is LIRFloatType)
            return Generator.EmitSub(new LIRConstantFloatValue(0, operand.Type), operand);

        if (!LIRGenerator.IsIntegerType(operand.Type))
            throw new InvalidOperationException($"Unary '-' cannot be applied to '{operand.Type}'.");

        var zero = Generator.EmitConvert(new LIRConstantIntValue(0), operand.Type);
        return Generator.EmitSub(zero, operand);
    }

    private LIRValue EmitBinary(BinaryExpressionNode node)
    {
        if (context.AnalysisContext.GetSymbol(node).Symbol is MethodSymbol { Kind: MethodSymbol.MethodKind.Operator } method)
            return Generator.EmitCall(GetCallTarget(method), EmitArguments([node.Left, node.Right], method));

        var left = Emit(node.Left);
        var right = Emit(node.Right);

        if (left.Type != right.Type && LIRGenerator.IsNumericType(left.Type) && LIRGenerator.IsNumericType(right.Type))
        {
            LIRType common = SelectCommonNumericType(left.Type, right.Type);

            left = Generator.EmitConvert(left, common);
            right = Generator.EmitConvert(right, common);
        }

        return node.Operator.Type switch
        {
            Parser.Tokenizer.Token.TokenType.Plus => Generator.EmitAdd(left, right),
            Parser.Tokenizer.Token.TokenType.Minus => Generator.EmitSub(left, right),
            Parser.Tokenizer.Token.TokenType.Star => Generator.EmitMul(left, right),
            Parser.Tokenizer.Token.TokenType.Slash => Generator.EmitDiv(left, right),
            Parser.Tokenizer.Token.TokenType.Percentage => Generator.EmitMod(left, right),
            Parser.Tokenizer.Token.TokenType.EqualEqual => Generator.EmitCmpEq(left, right),
            Parser.Tokenizer.Token.TokenType.NotEqual => Generator.EmitCmpNe(left, right),
            Parser.Tokenizer.Token.TokenType.Less => Generator.EmitCmpLt(left, right),
            Parser.Tokenizer.Token.TokenType.Greater => Generator.EmitCmpGt(left, right),
            Parser.Tokenizer.Token.TokenType.LessEqual => Generator.EmitCmpLe(left, right),
            Parser.Tokenizer.Token.TokenType.GreaterEqual => Generator.EmitCmpGe(left, right),
            _ => throw new Exception($"Unhandled operator: {node.Operator.Text}")
        };
    }
}
