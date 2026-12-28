using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record CastExpressionNode(TypeNode Type, ExpressionNode Expression) : ExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Type, Expression];
}

[ParserRule]
public class CastExpressionRule : ParserRule<CastExpressionNode>
{
    /// <inheritdoc/>
    public CastExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override CastExpressionNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.LParen);

        var type = RunRule<TypeRule, TypeNode>();
        Parser.Reader.Expect(TokenType.RParen);

        var expression = RunRule<UnaryExpressionRule, ExpressionNode>();

        return new CastExpressionNode(type, expression);
    }
}
