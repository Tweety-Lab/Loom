using System.Text;

namespace Loom.Parser.Tokenizer.Rules.Default;

[TokenizerRule]
public class NumberRule : TokenizerRule
{
    /// <inheritdoc />
    public override bool CanHandle(char current) => char.IsDigit(current);

    /// <inheritdoc />
    public override Token Read()
    {
        var sb = new StringBuilder();
        bool isDecimal = false;

        while (Reader.Peek() != -1 && char.IsDigit(Reader.PeekChar()))
            sb.Append((char)Reader.Read());

        if (Reader.Peek() == '.' && char.IsDigit(Reader.PeekChar(1)))
        {
            isDecimal = true;
            sb.Append((char)Reader.Read()); // .

            while (Reader.Peek() != -1 && char.IsDigit(Reader.PeekChar()))
                sb.Append((char)Reader.Read());
        }

        // Scientific notation
        if (Reader.Peek() is 'e' or 'E')
        {
            int offset = 1;
            int sign = Reader.Peek(offset);
            if (sign is '+' or '-')
                offset++;

            if (char.IsDigit(Reader.PeekChar(offset)))
            {
                isDecimal = true;
                sb.Append((char)Reader.Read()); // e/E

                if (sign is '+' or '-')
                    sb.Append((char)Reader.Read());

                while (Reader.Peek() != -1 && char.IsDigit(Reader.PeekChar()))
                    sb.Append((char)Reader.Read());
            }
        }

        return CreateToken(isDecimal ? Token.TokenType.DecimalLiteral : Token.TokenType.NumberLiteral, sb.ToString());
    }
}

