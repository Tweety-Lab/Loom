using Loom.Parser.Literals;
using Loom.Parser.Tokenizer;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

/// <summary> An integer literal. </summary>
public record NumberLiteralNode(int Value) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();

    /// <inheritdoc/>
    protected override object? GetValue() => Value;
}

[ParserRule]
public class NumberLiteralExpressionRule : ParserRule<NumberLiteralNode>
{
    private readonly NumberLiteralParser literalParser = new NumberLiteralParser();

    /// <inheritdoc/>
    public NumberLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override NumberLiteralNode ParseNode() => ParseToken(Parser.Reader.Expect(TokenType.NumberLiteral), negative: false);

    public NumberLiteralNode ParseSigned(Token token, bool negative) => ParseToken(token, negative);

    private NumberLiteralNode ParseToken(Token token, bool negative)
    {
        if (literalParser.TryParse(token, negative, out var value, out var diagnostic))
            return new NumberLiteralNode(value);

        if (diagnostic != null)
            Parser.DiagnosticContext?.Report(diagnostic.Value, token.Location);

        return new NumberLiteralNode(0);
    }
}
