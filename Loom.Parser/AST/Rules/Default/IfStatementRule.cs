using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record IfStatementNode(ExpressionNode Expression, BlockNode Body, BlockNode? ElseBody = null) : StatementNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => ElseBody is null ? [Expression, Body] : [Expression, Body, ElseBody];
}

[ParserRule]
public class IfStatementRule : StatementParserRule
{
    /// <inheritdoc/>
    public override bool RequiresTerminator => false;

    /// <inheritdoc/>
    public IfStatementRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override IfStatementNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.If); // if

        Parser.Reader.Expect(TokenType.LParen); // (
        var condition = RunRule<ExpressionRule, ExpressionNode>();
        Parser.Reader.Expect(TokenType.RParen); // )

        var body = ParseBranch();

        if (!Parser.Reader.Match(TokenType.Else))
            return new IfStatementNode(condition, body);

        return new IfStatementNode(condition, body, ParseBranch());
    }

    private BlockNode ParseBranch()
    {
        if (!Parser.Reader.Check(TokenType.LBrace))
            return new BlockNode([RunRule<StatementRule, StatementNode>()]); // Hacky single line conditionals

        return RunRule<MethodBlockRule, BlockNode>();
    }
}
