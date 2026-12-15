using System.Globalization;
using System.Text;

namespace SorterHome.Domain.Items;

/// <summary>
/// The text operations of JavaScript that the frontend uses for items (<c>trim()</c>, the regular
/// expression <c>\s+</c>, <c>normalize('NFD')</c>, <c>\p{M}</c> and <c>toLowerCase()</c>), written
/// so that the server gives the same result. .NET's own methods differ on some characters:
/// <list type="bullet">
/// <item><description><c>string.Trim()</c> and <c>char.IsWhiteSpace</c> treat U+0085 (next line) as a
/// space and U+FEFF (byte order mark) as not a space; JavaScript does the opposite.</description></item>
/// <item><description><c>ToLowerInvariant</c> has no final sigma (JavaScript writes Σ at the end of
/// a word as ς) and turns İ (U+0130) into a plain i (JavaScript gives i and a dot mark).</description></item>
/// <item><description><c>Normalize</c> throws for a lone surrogate; JavaScript keeps it.</description></item>
/// </list>
/// The tests (Tests/Items/JsTextTests.cs) compare every case with the results of the frontend.
/// </summary>
public static class JsText
{
    private const char CapitalSigma = '\u03A3';
    private const char FinalSigma = '\u03C2';
    private const char CapitalIWithDot = '\u0130';

    /// <summary>
    /// Whether JavaScript's <c>\s</c> and <c>trim()</c> see the character as a space: tab, line
    /// feed, vertical tab, form feed, carriage return, U+FEFF, the line and paragraph separators
    /// (U+2028, U+2029) and every space separator (U+0020, U+00A0, U+3000...).
    /// </summary>
    public static bool IsWhiteSpace(char c) =>
        c is '\t' or '\n' or '\v' or '\f' or '\r' or '\uFEFF' or '\u2028' or '\u2029'
        || char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;

    /// <summary>JavaScript's <c>text.trim()</c>.</summary>
    public static string Trim(string text)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>JavaScript's <c>text.trim().replace(/\s+/g, ' ')</c>: trimmed, every run of spaces one space.</summary>
    public static string TrimAndCollapseSpaces(string text)
    {
        var trimmed = Trim(text);
        var result = new StringBuilder(trimmed.Length);
        var inSpace = false;
        foreach (var c in trimmed)
        {
            if (IsWhiteSpace(c))
            {
                if (!inSpace)
                {
                    result.Append(' ');
                }

                inSpace = true;
            }
            else
            {
                result.Append(c);
                inSpace = false;
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// JavaScript's <c>text.normalize('NFD')</c>: a letter with an accent becomes the letter and the
    /// accent mark. A lone surrogate (half of a pair) is kept as it is, like JavaScript does, and
    /// the text around it is normalized.
    /// </summary>
    public static string NormalizeNfd(string text)
    {
        var result = new StringBuilder(text.Length);
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            if (char.IsSurrogate(text[i]))
            {
                result.Append(text[start..i].Normalize(NormalizationForm.FormD)).Append(text[i]);
                start = i + 1;
            }
        }

        return result.Append(text[start..].Normalize(NormalizationForm.FormD)).ToString();
    }

    /// <summary>JavaScript's <c>text.replace(/\p{M}/gu, '')</c>: removes every combining mark.</summary>
    public static string RemoveMarks(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var (start, length) in CodePoints(text))
        {
            if (!IsMark(text, start, length))
            {
                result.Append(text, start, length);
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// JavaScript's <c>text.toLowerCase()</c>: the simple lower case of each character, plus the
    /// two special cases that JavaScript applies in every language: U+0130 (İ) becomes two
    /// characters, i and the dot mark U+0307 (.NET gives a plain i), and the final sigma (Σ after a
    /// letter and not before another letter becomes ς, not σ).
    /// </summary>
    public static string ToLower(string text)
    {
        var points = CodePoints(text).ToList();
        var result = new StringBuilder(text.Length);
        for (var index = 0; index < points.Count; index++)
        {
            var (start, length) = points[index];
            if (length == 1 && char.IsSurrogate(text[start]))
            {
                result.Append(text[start]);
            }
            else if (length == 1 && text[start] == CapitalSigma && IsFinalSigma(text, points, index))
            {
                result.Append(FinalSigma);
            }
            else if (length == 1 && text[start] == CapitalIWithDot)
            {
                result.Append("i\u0307");
            }
            else
            {
                result.Append(Rune.ToLowerInvariant(Rune.GetRuneAt(text, start)).ToString());
            }
        }

        return result.ToString();
    }

    /// <summary>The start and length (1 or 2) of each code point; a lone surrogate counts as one.</summary>
    private static IEnumerable<(int Start, int Length)> CodePoints(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                yield return (i, 2);
                i++;
            }
            else
            {
                yield return (i, 1);
            }
        }
    }

    private static UnicodeCategory? CategoryAt(string text, int start, int length) =>
        length == 1 && char.IsSurrogate(text[start]) ? null : Rune.GetUnicodeCategory(Rune.GetRuneAt(text, start));

    private static bool IsMark(string text, int start, int length) =>
        CategoryAt(text, start, length) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// Unicode's Final_Sigma condition: a cased letter comes before the sigma and no cased letter
    /// comes after it, skipping the case-ignorable characters on both sides.
    /// </summary>
    private static bool IsFinalSigma(string text, List<(int Start, int Length)> points, int index)
    {
        var before = index - 1;
        while (before >= 0 && IsCaseIgnorable(text, points[before]))
        {
            before--;
        }

        if (before < 0 || !IsCased(text, points[before]))
        {
            return false;
        }

        var after = index + 1;
        while (after < points.Count && IsCaseIgnorable(text, points[after]))
        {
            after++;
        }

        return after >= points.Count || !IsCased(text, points[after]);
    }

    /// <summary>A letter that has upper and lower case (or is written in one of them).</summary>
    private static bool IsCased(string text, (int Start, int Length) point)
    {
        if (CategoryAt(text, point.Start, point.Length) is not { } category)
        {
            return false;
        }

        if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter)
        {
            return true;
        }

        var rune = Rune.GetRuneAt(text, point.Start);
        return Rune.ToLowerInvariant(rune) != rune || Rune.ToUpperInvariant(rune) != rune;
    }

    /// <summary>
    /// Characters that do not break a word for the final sigma: marks, format characters, modifier
    /// letters and symbols, and the apostrophes and points that can sit inside a word.
    /// </summary>
    private static bool IsCaseIgnorable(string text, (int Start, int Length) point)
    {
        if (point.Length == 1 && text[point.Start] is '\'' or '.' or ':' or '\u00B7' or '\u2018' or '\u2019' or '\u2024' or '\u2027')
        {
            return true;
        }

        return CategoryAt(text, point.Start, point.Length) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark
            or UnicodeCategory.Format
            or UnicodeCategory.ModifierLetter
            or UnicodeCategory.ModifierSymbol;
    }
}
