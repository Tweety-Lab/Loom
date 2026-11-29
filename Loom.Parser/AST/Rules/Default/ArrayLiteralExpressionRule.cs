using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record ArrayLiteralNode(List<ExpressionNode> Elements) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Elements;

    /// <inheritdoc/>
    protected override object? GetValue() => null; // TODO:
}

[ParserRule]
public class ArrayLiteralExpressionRule : ParserRule<ArrayLiteralNode>
{
    /// <inheritdoc/>
    public ArrayLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ArrayLiteralNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.LBracket); // [

        // elements
        var elements = new List<ExpressionNode>();
        if (Parser.Reader.Peek(0).Type != TokenType.RBracket)
        {
            elements.Add(Parser.GetRule<ExpressionRule>().Parse());

            while (Parser.Reader.Match(TokenType.Comma))
                elements.Add(Parser.GetRule<ExpressionRule>().Parse());
        }

        Parser.Reader.Expect(TokenType.RBracket); // ]

        return new ArrayLiteralNode(elements);
    }
}
