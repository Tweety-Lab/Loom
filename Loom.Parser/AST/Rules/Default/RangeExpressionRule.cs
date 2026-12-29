using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record RangeExpressionNode(ExpressionNode Start, ExpressionNode End) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Start, End];

    /// <inheritdoc/>
    protected override object? GetValue() => null; // TODO
}

[ParserRule]
public class RangeExpressionRule : ParserRule<RangeExpressionNode>
{
    /// <inheritdoc/>
    public RangeExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override RangeExpressionNode ParseNode()
    {
        // We cant make these expressions for now because this itself is an expression and thus causes infinite recursion

        var start = ParseBound();

        Parser.Reader.Expect(TokenType.PeriodPeriod); // ..

        var end = ParseBound();

        return new RangeExpressionNode(start, end);
    }

    private NumberLiteralNode ParseBound()
    {
        if (Parser.Reader.Match(TokenType.Minus))
        {
            var number = Parser.Reader.Expect(TokenType.NumberLiteral);
            return Parser.GetRule<NumberLiteralExpressionRule>().ParseSigned(number, negative: true);
        }

        return RunRule<NumberLiteralExpressionRule, NumberLiteralNode>();
    }
}

