using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record AttributeListNode : ListNode<AttributeApplicationNode>
{
    /// <summary> Initializes a new instance of the <see cref="AttributeListNode"/> class. </summary>
    public AttributeListNode(List<AttributeApplicationNode> attributes) : base(attributes) { }
}

[ParserRule]
public class AttributeListRule : ParserRule<AttributeListNode>
{
    /// <inheritdoc/>
    public AttributeListRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override AttributeListNode ParseNode()
    {
        var attributes = new List<AttributeApplicationNode>();
        while (Parser.Reader.Check(TokenType.LBracket))
            attributes.Add(RunRule<AttributeApplicationRule, AttributeApplicationNode>());

        return new AttributeListNode(attributes);
    }
}