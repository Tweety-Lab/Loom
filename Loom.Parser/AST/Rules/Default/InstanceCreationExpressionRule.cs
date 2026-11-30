using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record InstanceCreationExpresssionNode(IdentifierNameNode TypeName, IdentifierNameNode? ConstructorName, TypeArgumentListNode? TypeArguments, ArgumentListNode Arguments) : ExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => TypeArguments is null ? Arguments.Children.Prepend(TypeName) : Arguments.Children.Prepend(TypeArguments).Prepend(TypeName);
}

[ParserRule]
public class InstanceCreationExpressionRule : ParserRule<InstanceCreationExpresssionNode>
{
    /// <inheritdoc/>
    public InstanceCreationExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override InstanceCreationExpresssionNode ParseNode()
    {
        Parser.Reader.Expect(TokenType.New); // new
        IdentifierNameNode typeName = new IdentifierNameNode(Parser.Reader.Expect(TokenType.Identifier)); // type name

        IdentifierNameNode? constructorName = null;
        if (Parser.Reader.Match(TokenType.ColonColon))
            constructorName = new IdentifierNameNode(Parser.Reader.Expect(TokenType.Identifier));

        TypeArgumentListNode? typeArguments = null;
        if (Parser.Reader.Check(TokenType.Less))
            typeArguments = RunRule<TypeArgumentListRule, TypeArgumentListNode>();

        var arguments = RunRule<ArgumentListRule, ArgumentListNode>();

        return new InstanceCreationExpresssionNode(typeName, constructorName, typeArguments, arguments);
    }
}

