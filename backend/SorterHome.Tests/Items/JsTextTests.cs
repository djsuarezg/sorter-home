using SorterHome.Domain.Items;

namespace SorterHome.Tests.Items;

/// <summary>
/// The text rules of the server against the frontend. Every expected value was produced by the
/// frontend's own code with Node 24 (frontend/src/app/core/text-key.ts, and the one-line rules
/// <c>text.trim()</c>, <c>text.trim().replace(/\s+/g, ' ')</c> of item-category.ts and
/// <c>text.toLowerCase()</c>), so a difference between JavaScript and .NET makes a test fail.
/// Columns: input, textKey, cleanCategory, trim, toLowerCase (code points in hexadecimal).
/// </summary>
public sealed class JsTextTests
{
    public static TheoryData<string, string, string, string, string, string> FrontendResults => new()
    {
        { "accent", "004A 0061 0072 0064 00ED 006E", "006A 0061 0072 0064 0069 006E", "004A 0061 0072 0064 00ED 006E", "004A 0061 0072 0064 00ED 006E", "006A 0061 0072 0064 00ED 006E" },
        { "surrounding spaces", "0020 0020 004A 0041 0052 0044 0049 004E 0020 0020", "006A 0061 0072 0064 0069 006E", "004A 0041 0052 0044 0049 004E", "004A 0041 0052 0044 0049 004E", "0020 0020 006A 0061 0072 0064 0069 006E 0020 0020" },
        { "tabs and line breaks", "0009 0047 0061 0072 0064 0065 006E 000A 000D 0020 0074 006F 006F 006C 0073 000B 000C", "0067 0061 0072 0064 0065 006E 0020 0074 006F 006F 006C 0073", "0047 0061 0072 0064 0065 006E 0020 0074 006F 006F 006C 0073", "0047 0061 0072 0064 0065 006E 000A 000D 0020 0074 006F 006F 006C 0073", "0009 0067 0061 0072 0064 0065 006E 000A 000D 0020 0074 006F 006F 006C 0073 000B 000C" },
        { "U+0130 dotted capital I", "0130 0073 0074 0061 006E 0062 0075 006C", "0069 0073 0074 0061 006E 0062 0075 006C", "0130 0073 0074 0061 006E 0062 0075 006C", "0130 0073 0074 0061 006E 0062 0075 006C", "0069 0307 0073 0074 0061 006E 0062 0075 006C" },
        { "U+0131 dotless i", "0131 0074 0065 006D", "0131 0074 0065 006D", "0131 0074 0065 006D", "0131 0074 0065 006D", "0131 0074 0065 006D" },
        { "sharp s", "0053 0074 0072 0061 00DF 0065", "0073 0074 0072 0061 00DF 0065", "0053 0074 0072 0061 00DF 0065", "0053 0074 0072 0061 00DF 0065", "0073 0074 0072 0061 00DF 0065" },
        { "capital sharp s", "1E9E", "00DF", "1E9E", "1E9E", "00DF" },
        { "U+FEFF byte order mark", "FEFF 0042 006F 0078 FEFF", "0062 006F 0078", "0042 006F 0078", "0042 006F 0078", "FEFF 0062 006F 0078 FEFF" },
        { "U+0085 next line", "0085 0042 006F 0078 0085", "0085 0062 006F 0078 0085", "0085 0042 006F 0078 0085", "0085 0042 006F 0078 0085", "0085 0062 006F 0078 0085" },
        { "no-break space", "00A0 0042 006F 0078 00A0 0054 0077 006F", "0062 006F 0078 0020 0074 0077 006F", "0042 006F 0078 0020 0054 0077 006F", "0042 006F 0078 00A0 0054 0077 006F", "00A0 0062 006F 0078 00A0 0074 0077 006F" },
        { "ideographic space", "3000 0042 006F 0078 3000", "0062 006F 0078", "0042 006F 0078", "0042 006F 0078", "3000 0062 006F 0078 3000" },
        { "line and paragraph separators", "2028 0042 006F 0078 2029", "0062 006F 0078", "0042 006F 0078", "0042 006F 0078", "2028 0062 006F 0078 2029" },
        { "combining acute", "0043 0061 0066 0065 0301", "0063 0061 0066 0065", "0043 0061 0066 0065 0301", "0043 0061 0066 0065 0301", "0063 0061 0066 0065 0301" },
        { "several combining marks", "0061 0300 0301 0302 0062", "0061 0062", "0061 0300 0301 0302 0062", "0061 0300 0301 0302 0062", "0061 0300 0301 0302 0062" },
        { "enclosing mark", "0041 20DD", "0061", "0041 20DD", "0041 20DD", "0061 20DD" },
        { "spacing combining mark", "0915 093E", "0915", "0915 093E", "0915 093E", "0915 093E" },
        { "final sigma", "039F 0394 039F 03A3", "03BF 03B4 03BF 03C2", "039F 0394 039F 03A3", "039F 0394 039F 03A3", "03BF 03B4 03BF 03C2" },
        { "sigma alone", "03A3", "03C3", "03A3", "03A3", "03C3" },
        { "sigma inside words", "03A3 0391 03A3 0391", "03C3 03B1 03C3 03B1", "03A3 0391 03A3 0391", "03A3 0391 03A3 0391", "03C3 03B1 03C3 03B1" },
        { "sigma before a space", "039F 03A3 0020 03A3 039F", "03BF 03C2 0020 03C3 03BF", "039F 03A3 0020 03A3 039F", "039F 03A3 0020 03A3 039F", "03BF 03C2 0020 03C3 03BF" },
        { "Kelvin sign", "212A", "006B", "212A", "212A", "006B" },
        { "Angstrom sign", "212B", "0061", "212B", "212B", "00E5" },
        { "ligature fi", "FB01", "FB01", "FB01", "FB01", "FB01" },
        { "zero width space", "0041 200B 0042", "0061 200B 0062", "0041 200B 0042", "0041 200B 0042", "0061 200B 0062" },
        { "Mongolian vowel separator", "0041 180E 0042", "0061 180E 0062", "0041 180E 0042", "0041 180E 0042", "0061 180E 0062" },
        { "emoji (surrogate pair)", "0042 006F 0078 0020 1F4E6", "0062 006F 0078 0020 1F4E6", "0042 006F 0078 0020 1F4E6", "0042 006F 0078 0020 1F4E6", "0062 006F 0078 0020 1F4E6" },
        { "lone surrogate", "0041 D800 0042", "0061 D800 0062", "0041 D800 0042", "0041 D800 0042", "0061 D800 0062" },
    };

    [Theory]
    [MemberData(nameof(FrontendResults))]
    public void TextKey_matches_the_frontend(string name, string input, string textKey, string clean, string trim, string lower)
    {
        _ = (name, clean, trim, lower);
        Assert.Equal(textKey, CodePoints.Of(TextKey.Of(CodePoints.Parse(input))));
    }

    [Theory]
    [MemberData(nameof(FrontendResults))]
    public void Cleaning_a_category_matches_the_frontend(string name, string input, string textKey, string clean, string trim, string lower)
    {
        _ = (name, textKey, trim, lower);
        Assert.Equal(clean, CodePoints.Of(Categories.Clean(CodePoints.Parse(input))));
    }

    [Theory]
    [MemberData(nameof(FrontendResults))]
    public void Trim_matches_the_frontend(string name, string input, string textKey, string clean, string trim, string lower)
    {
        _ = (name, textKey, clean, lower);
        Assert.Equal(trim, CodePoints.Of(JsText.Trim(CodePoints.Parse(input))));
    }

    [Theory]
    [MemberData(nameof(FrontendResults))]
    public void ToLower_matches_the_frontend(string name, string input, string textKey, string clean, string trim, string lower)
    {
        _ = (name, textKey, clean, trim);
        Assert.Equal(lower, CodePoints.Of(JsText.ToLower(CodePoints.Parse(input))));
    }

    [Theory]
    [InlineData("FEFF", true)]
    [InlineData("2028", true)]
    [InlineData("2029", true)]
    [InlineData("00A0", true)]
    [InlineData("0009", true)]
    [InlineData("000B", true)]
    [InlineData("0085", false)]
    [InlineData("200B", false)]
    [InlineData("180E", false)]
    public void Spaces_are_the_ones_of_JavaScript_not_of_dotnet(string hex, bool isSpace)
    {
        var c = CodePoints.Parse(hex)[0];

        Assert.Equal(isSpace, JsText.IsWhiteSpace(c));
    }

    [Fact]
    public void Dotnet_alone_would_differ_on_U_FEFF_and_U_0085()
    {
        // The reason JsText exists: .NET's own rules give the opposite answer for these two.
        Assert.False(char.IsWhiteSpace(CodePoints.Parse("FEFF")[0]));
        Assert.True(char.IsWhiteSpace(CodePoints.Parse("0085")[0]));
        Assert.Equal("03BF 03B4 03BF 03C3", CodePoints.Of(CodePoints.Parse("039F 0394 039F 03A3").ToLowerInvariant()));
    }

    [Fact]
    public void Keeps_the_line_breaks_inside_when_it_only_trims()
    {
        Assert.Equal("Line 1\nLine 2", JsText.Trim("  Line 1\nLine 2 \n"));
    }
}
