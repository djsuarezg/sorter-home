using System.Globalization;
using System.Text;

namespace SorterHome.Tests.Items;

/// <summary>
/// Writes texts as their code points in hexadecimal ("004A 00ED"), the way the frontend's results
/// were printed with Node. The exotic characters of the tests (invisible spaces, marks, lone
/// surrogates) are easier to read and to compare this way than inside string literals.
/// </summary>
internal static class CodePoints
{
    /// <summary>The text of these code points; "D800" alone gives a lone surrogate.</summary>
    public static string Parse(string hex)
    {
        var text = new StringBuilder();
        foreach (var part in hex.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var value = int.Parse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            text.Append(value is >= 0xD800 and <= 0xDFFF ? ((char)value).ToString() : char.ConvertFromUtf32(value));
        }

        return text.ToString();
    }

    /// <summary>The code points of a text, like JavaScript's [...text]: a pair counts once, a lone surrogate as itself.</summary>
    public static string Of(string text)
    {
        var parts = new List<string>();
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                parts.Add(char.ConvertToUtf32(text[i], text[i + 1]).ToString("X4", CultureInfo.InvariantCulture));
                i++;
            }
            else
            {
                parts.Add(((int)text[i]).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return string.Join(' ', parts);
    }
}
