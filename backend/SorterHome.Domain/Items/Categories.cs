namespace SorterHome.Domain.Items;

/// <summary>
/// Categories are free text and there is no separate list of them: the categories in use are the
/// ones of the existing items of the household, in every room. These are the rules to clean them
/// and to reuse a spelling, the same as the frontend's item-category.ts.
/// </summary>
public static class Categories
{
    /// <summary>A category as it is saved: trimmed, every run of spaces one space (the frontend's <c>cleanCategory</c>).</summary>
    public static string Clean(string? text) => JsText.TrimAndCollapseSpaces(text ?? "");

    /// <summary>
    /// The category to save for a cleaned text: the spelling already in use when the category
    /// exists ("navidad" becomes "Navidad"), compared with <see cref="TextKey"/>; otherwise the
    /// cleaned text itself. An empty text stays empty (no category). If the categories in use have
    /// two spellings with the same key (possible only after two writes at the same time), the
    /// first one in ordinal order is used, so the choice is always the same.
    /// </summary>
    public static string Canonical(string cleaned, IEnumerable<string> categoriesInUse)
    {
        if (cleaned.Length == 0)
        {
            return "";
        }

        var key = TextKey.Of(cleaned);
        return categoriesInUse
            .Where(category => category.Length > 0 && TextKey.Of(category) == key)
            .Order(StringComparer.Ordinal)
            .FirstOrDefault() ?? cleaned;
    }
}
