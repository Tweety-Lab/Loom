using Loom.Parser.Literals;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public record StringLiteralNode(int[] Value) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();

    /// <inheritdoc/>
    protected override object? GetValue() => Value;
}

[ParserRule]
public class StringLiteralExpressionRule : ParserRule<StringLiteralNode>
{
    private readonly StringLiteralParser literalParser = new StringLiteralParser();

    /// <inheritdoc/>
    public StringLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override StringLiteralNode ParseNode()
    {
        var token = Parser.Reader.Expect(TokenType.StringLiteral);

        if (literalParser.TryParse(token, out var value, out var diagnostic))
            return new StringLiteralNode(value);

        if (diagnostic != null)
            Parser.DiagnosticContext?.Report(diagnostic.Value, token.Location);

        return new StringLiteralNode([]);
    }
}