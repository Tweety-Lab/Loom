using Loom.Parser.Tokenizer;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record AttributeApplicationNode(Token Name, ArgumentListNode Arguments) : ASTNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Arguments];
}

[ParserRule]
public class AttributeApplicationRule : ParserRule<AttributeApplicationNode>
{
    /// <inheritdoc/>
    public AttributeApplicationRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override AttributeApplicationNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.LBracket); // [
        var name = Parser.Reader.Expect(TokenType.Identifier); // attribute name

        var arguments = Parser.Reader.Check(TokenType.LParen) ? RunRule<ArgumentListRule, ArgumentListNode>() : Parser.Empty(new ArgumentListNode([]));

        Parser.Reader.Expect(TokenType.RBracket); // ]

        return new AttributeApplicationNode(name, arguments);
    }
}