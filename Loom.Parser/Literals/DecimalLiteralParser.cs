using static Loom.Common.Diagnostics.DiagnosticDescription;
using Loom.Common.Diagnostics;
using Loom.Parser.Tokenizer;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using static Loom.Parser.Tokenizer.Token;

namespace Loom.Parser.Literals;

/// <summary>
/// Parses decimal (floating-point) literals.
/// </summary>
public class DecimalLiteralParser : ILiteralParser<double>
{
    public static readonly DiagnosticDescription ExpectedDecimal = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "Expected a decimal literal, found '{0}'.");
    public static readonly DiagnosticDescription InvalidDecimal = new($"LM{Code:D4}", Diagnostic.DiagnosticLevel.Error, "'{0}' is not a valid decimal literal.");

    /// <inheritdoc/>
    public bool TryParse(Token token, [NotNullWhen(true)] out double result, out DiagnosticDescription? diagnostic) => TryParse(token, false, out result, out diagnostic);

    /// <summary> Parses a decimal literal. </summary>
    public bool TryParse(Token token, bool negative, out double result, out DiagnosticDescription? diagnostic)
    {
        diagnostic = null;

        if (token.Type != TokenType.DecimalLiteral)
        {
            diagnostic = ExpectedDecimal with { Format = $"Expected a decimal literal, found '{token.Text}'." };
            result = 0;
            return false;
        }

        string text = negative ? $"-{token.Text}" : token.Text;

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result) || !double.IsFinite(result))
        {
            diagnostic = InvalidDecimal with { Format = $"'{text}' is not a valid decimal literal." };
            result = 0;
            return false;
        }

        return true;
    }
}
