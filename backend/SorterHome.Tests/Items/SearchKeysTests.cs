using SorterHome.Domain.Items;

namespace SorterHome.Tests.Items;

/// <summary>The search fields of an item, in the Domain alone.</summary>
public sealed class SearchKeysTests
{
    [Fact]
    public void Apply_sets_the_keys_the_default_name_flag_and_the_version()
    {
        var item = new Item
        {
            Name = "Item 3",
            Description = "Black\n\nUSB  cable",
            Category = " JARDÍN ",
        };

        SearchKeys.Apply(item);

        Assert.Equal(
            ("item 3", "black usb cable", "jardin", true, SearchKeys.CurrentVersion),
            (item.NameKey, item.DescriptionKey, item.CategoryKey, item.HasDefaultName, item.SearchKeysVersion));
    }

    [Fact]
    public void For_gives_an_empty_category_key_for_no_category_and_for_a_category_of_marks_only()
    {
        Assert.Equal("", SearchKeys.For("Nails", "", "").CategoryKey);
        Assert.Equal("", SearchKeys.For("Nails", "", CodePoints.Parse("0301")).CategoryKey);
    }

    [Fact]
    public void For_marks_only_automatic_names()
    {
        Assert.True(SearchKeys.For("item 12", "", "").HasDefaultName);
        Assert.False(SearchKeys.For("Item 03", "", "").HasDefaultName);
    }
}
