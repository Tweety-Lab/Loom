using Loom.Parser.Literals;
using Loom.Parser.Tokenizer;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

/// <summary> A decimal literal. </summary>
public record DecimalLiteralNode(double Value) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();

    /// <inheritdoc/>
    protected override object? GetValue() => Value;
}

[ParserRule]
public class DecimalLiteralExpressionRule : ParserRule<DecimalLiteralNode>
{
    private readonly DecimalLiteralParser literalParser = new DecimalLiteralParser();

    /// <inheritdoc/>
    public DecimalLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override DecimalLiteralNode ParseNode() => ParseToken(Parser.Reader.Expect(TokenType.DecimalLiteral), negative: false);

    public DecimalLiteralNode ParseSigned(Token token, bool negative) => ParseToken(token, negative);

    private DecimalLiteralNode ParseToken(Token token, bool negative)
    {
        if (literalParser.TryParse(token, negative, out var value, out var diagnostic))
            return new DecimalLiteralNode(value);

        if (diagnostic != null)
            Parser.DiagnosticContext?.Report(diagnostic.Value, token.Location);

        return new DecimalLiteralNode(0);
    }
}
