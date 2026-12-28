using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public abstract record ExpressionNode : ASTNode
{
    protected ExpressionNode() { }
    protected ExpressionNode(Span span) : base(span) { }

    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();
}

[ParserRule]
public class ExpressionRule : ParserRule<ExpressionNode>
{
    /// <inheritdoc/>
    public ExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ExpressionNode ParseNode() => RunRule<EqualityExpressionRule, ExpressionNode>();
}

[ParserRule]
public class PrimaryExpressionRule : ParserRule<ExpressionNode>
{
    /// <inheritdoc/>
    public PrimaryExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ExpressionNode ParseNode()
    {
        if (TryRunRule<LiteralExpressionRule, LiteralExpressionNode>(out var literal))
            return literal;

        if (TryRunRule<InstanceCreationExpressionRule, InstanceCreationExpresssionNode>(out var instanceCreation))
            return instanceCreation;

        if (TryRunRule<SizeOfExpressionRule, SizeOfExpressionNode>(out var sizeOfExpression))
            return sizeOfExpression;

        if (TryRunRule<ParenthesizedExpressionRule, ExpressionNode>(out var parenthesizedExpression))
            return parenthesizedExpression;

        if (Parser.Reader.Current.Type is TokenType.Identifier or TokenType.Self)
            return new IdentifierNameNode(Parser.Reader.Advance());

        throw new ParseFailureException(Parser.Reader.Current, $"Unexpected token: '{Parser.Reader.Current.Text}' type={Parser.Reader.Current.Type}");
    }
}
