using Loom.Parser.Literals;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

/// <summary>
/// A boolean literal, holding the value it represents.
/// </summary>
public record BooleanLiteralNode(bool Value) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();

    /// <inheritdoc/>
    protected override object? GetValue() => Value;
}

[ParserRule]
public class BooleanLiteralExpressionRule : ParserRule<BooleanLiteralNode>
{
    private readonly BooleanLiteralParser literalParser = new BooleanLiteralParser();

    /// <inheritdoc/>
    public BooleanLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override BooleanLiteralNode ParseNode()
    {
        var token = Parser.Reader.ExpectAny(t => t.Type is TokenType.True or TokenType.False);

        if (literalParser.TryParse(token, out var value, out var diagnostic))
            return new BooleanLiteralNode(value);

        if (diagnostic != null)
            Parser.DiagnosticContext?.Report(diagnostic.Value, token.Location);

        return new BooleanLiteralNode(false);
    }
}
