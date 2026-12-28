using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

[ParserRule]
public class ParenthesizedExpressionRule : ParserRule<ExpressionNode>
{
    /// <inheritdoc/>
    public ParenthesizedExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ExpressionNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.LParen);

        var expression = RunRule<ExpressionRule, ExpressionNode>();
        Parser.Reader.Expect(TokenType.RParen);

        return expression;
    }
}
