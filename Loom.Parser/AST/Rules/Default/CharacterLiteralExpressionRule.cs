using Loom.Parser.Literals;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

/// <summary>
/// A character literal, holding the Unicode scalar value it represents.
/// </summary>
public record CharacterLiteralNode(int Value) : LiteralExpressionNode
{
    /// <inheritdoc/>
    public override IEnumerable<ASTNode> Children => Enumerable.Empty<ASTNode>();

    /// <inheritdoc/>
    protected override object? GetValue() => Value;
}

[ParserRule]
public class CharacterLiteralExpressionRule : ParserRule<CharacterLiteralNode>
{
    private readonly CharacterLiteralParser literalParser = new CharacterLiteralParser();

    /// <inheritdoc/>
    public CharacterLiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override CharacterLiteralNode ParseNode()
    {
        var token = Parser.Reader.Expect(TokenType.CharacterLiteral);

        if (literalParser.TryParse(token, out var value, out var diagnostic))
            return new CharacterLiteralNode(value);

        if (diagnostic != null)
            Parser.DiagnosticContext?.Report(diagnostic.Value, token.Location);

        return new CharacterLiteralNode(0);
    }
}
