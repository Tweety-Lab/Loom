using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record CallExpressionNode(ExpressionNode Callee, TypeArgumentListNode TypeArguments, ArgumentListNode Arguments) : ExpressionNode(Callee.Span)
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => [Callee, TypeArguments, Arguments];
}

[ParserRule]
public class CallExpressionRule : ParserRule<CallExpressionNode>
{
    /// <inheritdoc/>
    public CallExpressionRule(LoomParser parser) : base(parser) { }

    /// <summary> The receiver the call is being parsed on. Must be set before running this rule. </summary>
    public ExpressionNode Callee { get; set; } = null!;

    /// <inheritdoc/>
    public override CallExpressionNode ParseNode()
    {
        // Snapshot the callee before parsing children
        // Nested calls reuse this rule instance and overwrite the property
        var target = Callee;

        // Type Arguments
        var typeArguments = Parser.Reader.Check(TokenType.Less) ? RunRule<TypeArgumentListRule, TypeArgumentListNode>() : Parser.Empty(new TypeArgumentListNode([]));

        var arguments = RunRule<ArgumentListRule, ArgumentListNode>();

        return new CallExpressionNode(target, typeArguments, arguments);
    }
}