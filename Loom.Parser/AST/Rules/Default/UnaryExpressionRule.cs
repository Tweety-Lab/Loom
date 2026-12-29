using Loom.Parser.Tokenizer;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record IncrementExpressionNode(ExpressionNode Target, Token Operator, bool IsPrefix) : ExpressionNode(IsPrefix ? Span.Cover(Span.FromToken(Operator), Target.Span) : Span.Cover(Target.Span, Span.FromToken(Operator)))
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Target];
}

public record UnaryExpressionNode(Token Operator, ExpressionNode Operand) : ExpressionNode(Span.Cover(Span.FromToken(Operator), Operand.Span))
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Operand];
}

[ParserRule]
public class UnaryExpressionRule : ParserRule<ExpressionNode>
{
    /// <inheritdoc/>
    public UnaryExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ExpressionNode ParseNode()
    {
        if (Parser.Reader.Current.Type is TokenType.PlusPlus or TokenType.MinusMinus)
        {
            var op = Parser.Reader.Advance();
            return new IncrementExpressionNode(RunRule<UnaryExpressionRule, ExpressionNode>(), op, true);
        }

        if (Parser.Reader.Check(TokenType.Minus))
        {
            var op = Parser.Reader.Advance();

            if (Parser.Reader.Check(TokenType.NumberLiteral))
            {
                var number = Parser.Reader.Advance();
                return Parser.GetRule<NumberLiteralExpressionRule>().ParseSigned(number, negative: true);
            }

            if (Parser.Reader.Check(TokenType.DecimalLiteral))
            {
                var number = Parser.Reader.Advance();
                return Parser.GetRule<DecimalLiteralExpressionRule>().ParseSigned(number, negative: true);
            }

            return new UnaryExpressionNode(op, RunRule<UnaryExpressionRule, ExpressionNode>());
        }

        if (Parser.Reader.Check(TokenType.LParen) && TryRunRule<CastExpressionRule, CastExpressionNode>(out var cast))
            return cast;

        return RunRule<PostfixExpressionRule, ExpressionNode>();
    }
}
