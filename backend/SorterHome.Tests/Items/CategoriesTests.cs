using SorterHome.Domain.Items;

namespace SorterHome.Tests.Items;

/// <summary>Cleaning categories and reusing their spelling, in the Domain alone.</summary>
public sealed class CategoriesTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("  Garden   tools ", "Garden tools")]
    [InlineData("Garden\t\ntools", "Garden tools")]
    public void Clean_trims_and_makes_every_run_of_spaces_one_space(string? text, string expected)
    {
        Assert.Equal(expected, Categories.Clean(text));
    }

    [Theory]
    [InlineData("navidad", "Navidad")]
    [InlineData("NAVIDAD", "Navidad")]
    [InlineData("jardin", "Jardín")]
    [InlineData("JARDÍN", "Jardín")]
    [InlineData("garden tools", "Garden Tools")]
    public void Canonical_reuses_the_spelling_in_use(string cleaned, string expected)
    {
        Assert.Equal(expected, Categories.Canonical(cleaned, ["Navidad", "Jardín", "Garden Tools"]));
    }

    [Fact]
    public void Canonical_keeps_a_new_category_as_it_was_typed()
    {
        Assert.Equal("Tools", Categories.Canonical("Tools", ["Navidad"]));
    }

    [Fact]
    public void Canonical_keeps_no_category_empty()
    {
        Assert.Equal("", Categories.Canonical("", ["Navidad", ""]));
    }

    [Fact]
    public void Canonical_takes_the_first_spelling_in_ordinal_order_when_there_are_two()
    {
        // 'N' (0x4E) comes before 'n' (0x6E), and "NAVIDAD" before "Navidad".
        Assert.Equal("NAVIDAD", Categories.Canonical("navidad", ["navidad", "Navidad", "NAVIDAD"]));
    }

    [Fact]
    public void Canonical_does_not_match_a_different_category()
    {
        Assert.Equal("Jardines", Categories.Canonical("Jardines", ["Jardín"]));
    }
}
