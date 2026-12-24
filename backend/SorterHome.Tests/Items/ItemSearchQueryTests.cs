using SorterHome.Domain.Items;
using SorterHome.Domain.Validation;

namespace SorterHome.Tests.Items;

/// <summary>The parameters of the search (FR-11), in the Domain alone. Same rules as the frontend's item-search.ts.</summary>
public sealed class ItemSearchQueryTests
{
    [Fact]
    public void The_words_are_the_text_key_split_at_its_spaces()
    {
        var query = Create(text: "  Cámara\tUSB   CABLE ");

        Assert.Equal(["camara", "usb", "cable"], query.Words);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_text_without_words_gives_no_words(string? text)
    {
        Assert.Empty(Create(text: text).Words);
    }

    [Fact]
    public void Is_empty_with_no_words_and_no_filter()
    {
        Assert.True(Create(text: "  ").IsEmpty);
        Assert.True(Create(category: "   ").IsEmpty);
        Assert.True(Create(noCategory: false, outOfContainer: false, toComplete: false).IsEmpty);
    }

    [Fact]
    public void Is_not_empty_with_a_word_or_any_one_filter()
    {
        Assert.False(Create(text: "cab").IsEmpty);
        Assert.False(Create(category: "Tools").IsEmpty);
        Assert.False(Create(noCategory: true).IsEmpty);
        Assert.False(Create(roomId: Guid.CreateVersion7()).IsEmpty);
        Assert.False(Create(outOfContainer: true).IsEmpty);
        Assert.False(Create(toComplete: true).IsEmpty);
    }

    [Fact]
    public void Compares_the_category_by_its_key()
    {
        Assert.Equal("jardin", Create(category: "  JARDÍN ").CategoryKey);
    }

    [Fact]
    public void No_category_wins_over_a_category()
    {
        var query = Create(category: "Tools", noCategory: true);

        Assert.True(query.NoCategory);
        Assert.Null(query.CategoryKey);
    }

    [Fact]
    public void The_page_starts_at_0_with_50_results()
    {
        var query = Create(text: "cab");

        Assert.Equal((0, 50), (query.Offset, query.Limit));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 100)]
    public void Accepts_the_limits_of_the_page(int offset, int limit)
    {
        var query = Create(offset: offset, limit: limit);

        Assert.Equal((offset, limit), (query.Offset, query.Limit));
    }

    [Fact]
    public void Accepts_a_text_of_200_characters()
    {
        Assert.Single(Create(text: new string('a', 200)).Words);
    }

    [Fact]
    public void Returns_every_error_at_once()
    {
        var result = ItemSearchQuery.Create(new string('a', 201), null, null, null, null, null, -1, 101);

        Assert.Null(result.Value);
        Assert.Equal(
            [
                new ValidationError("Q", ItemSearchQuery.TextTooLong),
                new ValidationError("Offset", ItemSearchQuery.OffsetNegative),
                new ValidationError("Limit", ItemSearchQuery.LimitOutOfRange),
            ],
            result.Errors);
    }

    [Fact]
    public void Rejects_a_limit_of_0()
    {
        Assert.Equal(
            [new ValidationError("Limit", ItemSearchQuery.LimitOutOfRange)],
            ItemSearchQuery.Create(null, null, null, null, null, null, null, 0).Errors);
    }

    private static ItemSearchQuery Create(
        string? text = null,
        string? category = null,
        bool? noCategory = null,
        Guid? roomId = null,
        bool? outOfContainer = null,
        bool? toComplete = null,
        int? offset = null,
        int? limit = null) =>
        ItemSearchQuery.Create(text, category, noCategory, roomId, outOfContainer, toComplete, offset, limit).Value!;
}
