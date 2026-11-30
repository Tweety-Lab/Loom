using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

// TODO: We should seperate allows logic
public record TypeConstraintNode(bool Allows, TypeNode Type) : ASTNode(Type.Span)
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Type];
}

public record TypeConstraintListNode : ListNode<TypeConstraintNode>
{
    /// <summary> Initializes a new instance of the <see cref="TypeConstraintListNode"/> class. </summary>
    public TypeConstraintListNode(List<TypeConstraintNode> constraints) : base(constraints) { }
}

[ParserRule]
public class TypeConstraintListRule : ParserRule<TypeConstraintListNode>
{
    /// <inheritdoc/>
    public TypeConstraintListRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override TypeConstraintListNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.Colon);

        bool allows = Parser.Reader.Match(TokenType.Allows);
        var type = RunRule<TypeRule, TypeNode>();

        return new TypeConstraintListNode([new TypeConstraintNode(allows, type)]);
    }
}