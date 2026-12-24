using SorterHome.Domain.Validation;

namespace SorterHome.Domain.Items;

/// <summary>
/// A search of items (FR-11), read from the parameters of GET /api/items: the words of the text,
/// the filters and the page. It follows the frontend's rules (frontend/src/app/core/item-search.ts):
/// the words are the <see cref="TextKey"/> of the text split at its spaces; a category whose key is
/// empty is no filter; "no category" wins over a category; and a search with no words and no filter
/// is empty and lists nothing.
/// </summary>
public sealed class ItemSearchQuery
{
    public const int TextMaxLength = 200;
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    public const string TextTooLong = "Search text must have at most 200 characters.";
    public const string OffsetNegative = "Offset must be 0 or more.";
    public const string LimitOutOfRange = "Limit must be from 1 to 100.";

    private ItemSearchQuery(
        IReadOnlyList<string> words,
        string? categoryKey,
        bool noCategory,
        Guid? roomId,
        bool outOfContainer,
        bool toComplete,
        int offset,
        int limit)
    {
        Words = words;
        CategoryKey = categoryKey;
        NoCategory = noCategory;
        RoomId = roomId;
        Out = outOfContainer;
        ToComplete = toComplete;
        Offset = offset;
        Limit = limit;
    }

    /// <summary>The normalized words that must all appear in the name or the description.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>The key of the category to keep, or null for any category.</summary>
    public string? CategoryKey { get; }

    /// <summary>Only the items without a category (their category key is empty).</summary>
    public bool NoCategory { get; }

    public Guid? RoomId { get; }

    /// <summary>Only the items with units out of their container.</summary>
    public bool Out { get; }

    /// <summary>Only the items with an automatic name ("Item 3").</summary>
    public bool ToComplete { get; }

    public int Offset { get; }

    public int Limit { get; }

    /// <summary>True when there are no words and no filter: then no item is listed.</summary>
    public bool IsEmpty =>
        Words.Count == 0 && CategoryKey is null && !NoCategory && RoomId is null && !Out && !ToComplete;

    /// <summary>
    /// Reads the parameters. Missing values mean "not set"; the page starts at 0 and has 50 results.
    /// Returns every rule broken: the text has at most 200 characters, the offset is 0 or more, and
    /// the limit is from 1 to 100.
    /// </summary>
    public static Result<ItemSearchQuery> Create(
        string? text,
        string? category,
        bool? noCategory,
        Guid? roomId,
        bool? outOfContainer,
        bool? toComplete,
        int? offset,
        int? limit)
    {
        var errors = new List<ValidationError>();
        if (text is { Length: > TextMaxLength })
        {
            errors.Add(new ValidationError("Q", TextTooLong));
        }

        if (offset < 0)
        {
            errors.Add(new ValidationError("Offset", OffsetNegative));
        }

        if (limit is < 1 or > MaxLimit)
        {
            errors.Add(new ValidationError("Limit", LimitOutOfRange));
        }

        if (errors.Count > 0)
        {
            return Result<ItemSearchQuery>.Failure(errors);
        }

        var key = TextKey.Of(text ?? "");
        string[] words = key.Length == 0 ? [] : key.Split(' ');
        var none = noCategory == true;
        var categoryKey = none || category is null ? null : TextKey.Of(category);
        return Result<ItemSearchQuery>.Success(new ItemSearchQuery(
            words,
            categoryKey is { Length: 0 } ? null : categoryKey,
            none,
            roomId,
            outOfContainer == true,
            toComplete == true,
            offset ?? 0,
            limit ?? DefaultLimit));
    }
}
