using SorterHome.Domain.Items;

namespace SorterHome.Tests.Items;

/// <summary>The automatic name of a new item, in the Domain alone.</summary>
public sealed class ItemNamesTests
{
    [Fact]
    public void Starts_at_1()
    {
        Assert.Equal("Item 1", ItemNames.Next([]));
    }

    [Fact]
    public void Takes_the_lowest_free_number()
    {
        Assert.Equal("Item 2", ItemNames.Next(["Item 1", "Item 3"]));
        Assert.Equal("Item 4", ItemNames.Next(["Item 3", "Item 1", "Item 2"]));
    }

    [Fact]
    public void Ignores_upper_and_lower_case()
    {
        Assert.Equal("Item 3", ItemNames.Next(["item 1", "ITEM 2"]));
    }

    [Theory]
    [InlineData("Item 01")]
    [InlineData("Item  1")]
    [InlineData("Item 1a")]
    [InlineData("Item1")]
    [InlineData("Nails")]
    public void Only_an_exact_name_uses_a_number(string name)
    {
        Assert.Equal("Item 1", ItemNames.Next([name]));
    }

    // From the frontend with Node: "x".toLowerCase() === "item 1" for each name.
    [Theory]
    [InlineData("0049 0054 0045 004D 0020 0031", true)]
    [InlineData("0069 0074 0065 006D 0020 0031", true)]
    [InlineData("0131 0074 0065 006D 0020 0031", false)]
    [InlineData("0130 0074 0065 006D 0020 0031", false)]
    [InlineData("0049 0074 0065 006D 00A0 0031", false)]
    public void Counts_a_name_exactly_like_the_frontend(string hexName, bool usesOne)
    {
        Assert.Equal(usesOne ? "Item 2" : "Item 1", ItemNames.Next([CodePoints.Parse(hexName)]));
    }

    // From the frontend with Node 24: isDefaultItemName(name) for each name (item.model.ts).
    [Theory]
    [InlineData("0049 0074 0065 006D 0020 0031", true)]
    [InlineData("0069 0074 0065 006D 0020 0033", true)]
    [InlineData("0049 0054 0045 004D 0020 0031 0032", true)]
    [InlineData("0049 0074 0065 006D 0020 0030 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0030", false)]
    [InlineData("0049 0074 0065 006D", false)]
    [InlineData("0049 0074 0065 006D 0020", false)]
    [InlineData("004D 0079 0020 0049 0074 0065 006D 0020 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0020 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0033 0020", false)]
    [InlineData("0131 0074 0065 006D 0020 0033", false)]
    [InlineData("0130 0074 0065 006D 0020 0033", false)]
    [InlineData("0049 0074 0065 006D 00A0 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 002B 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0031 0065 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0030 0078 0031 0030", false)]
    [InlineData("0049 0074 0065 006D 0020 0033 002E 0030", false)]
    [InlineData("0049 0074 0065 006D 0020 002D 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0039 0030 0030 0037 0031 0039 0039 0032 0035 0034 0037 0034 0030 0039 0039 0031", true)]
    [InlineData("0049 0074 0065 006D 0020 0039 0030 0030 0037 0031 0039 0039 0032 0035 0034 0037 0034 0030 0039 0039 0032", false)]
    [InlineData("0049 0074 0065 006D 0020 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039 0039", false)]
    [InlineData("00CD 0074 0065 006D 0020 0033", false)]
    [InlineData("0049 0074 0065 006D 0020 0663", false)]
    public void IsDefault_matches_the_frontend(string hexName, bool isDefault)
    {
        Assert.Equal(isDefault, ItemNames.IsDefault(CodePoints.Parse(hexName)));
    }
}
