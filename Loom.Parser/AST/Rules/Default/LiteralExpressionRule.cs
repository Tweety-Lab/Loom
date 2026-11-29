using System.Diagnostics.CodeAnalysis;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.AST.Rules.Default;

public abstract record LiteralExpressionNode : ExpressionNode
{
    /// <summary> Attempts to get the compile time value of this literal. </summary>
    public bool TryGetValue<T>([NotNullWhen(true)] out T? value)
    {
        value = default(T);

        object? attempt = GetValue();
        if (attempt == null)
            return false;

        if (attempt.GetType() != typeof(T))
            return false;

        value = (T)attempt;

        return true;
    }

    /// <summary> Gets the compile time value of this literal. </summary>
    protected abstract object? GetValue();
}


[ParserRule]
public class LiteralExpressionRule : ParserRule<LiteralExpressionNode>
{
    /// <inheritdoc/>
    public LiteralExpressionRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    public override LiteralExpressionNode ParseNode()
    {
        if (TryRunRule<RangeExpressionRule, RangeExpressionNode>(out var range))
            return range;

        if (TryRunRule<ArrayLiteralExpressionRule, ArrayLiteralNode>(out var array))
            return array;

        if (TryRunRule<StringLiteralExpressionRule, StringLiteralNode>(out var text))
            return text;

        if (TryRunRule<CharacterLiteralExpressionRule, CharacterLiteralNode>(out var character))
            return character;

        if (TryRunRule<BooleanLiteralExpressionRule, BooleanLiteralNode>(out var boolean))
            return boolean;

        if (TryRunRule<NumberLiteralExpressionRule, NumberLiteralNode>(out var number))
            return number;

        if (TryRunRule<DefaultExpressionRule, DefaultExpressionNode>(out var @default))
            return @default;

        throw new ParseFailureException(Parser.Reader.Current, $"Unexpected token: '{Parser.Reader.Current.Text}' type={Parser.Reader.Current.Type}");
    }
}