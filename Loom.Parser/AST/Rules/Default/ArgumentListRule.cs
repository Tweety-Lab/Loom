using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record ArgumentListNode : ListNode<ExpressionNode>
{
    /// <summary> Initializes a new instance of the <see cref="ArgumentListNode"/> class. </summary>
    public ArgumentListNode(List<ExpressionNode> arguments) : base(arguments) { }
}

[ParserRule]
public class ArgumentListRule : ParserRule<ArgumentListNode>
{
    /// <inheritdoc/>
    public ArgumentListRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override ArgumentListNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.LParen); // (

        var arguments = new List<ExpressionNode>();
        if (Parser.Reader.Peek(0).Type != TokenType.RParen)
        {
            do
            {
                arguments.Add(RunRule<ExpressionRule, ExpressionNode>());
            }
            while (Parser.Reader.Match(TokenType.Comma));
        }

        Parser.Reader.Expect(TokenType.RParen); // )

        return new ArgumentListNode(arguments);
    }
}