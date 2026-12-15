namespace SorterHome.Domain.Items;

/// <summary>
/// The text used to compare two texts the way a person reads them: it ignores upper and lower
/// case, accents (diacritics), and surrounding and repeated spaces, so "Jardín", "jardin" and
/// " JARDIN " give the same key. It is the same normalization as the frontend's <c>textKey</c>
/// (frontend/src/app/core/text-key.ts): change both together. Categories are compared with it,
/// and the search of step 5.4c will use it for names and descriptions.
/// </summary>
public static class TextKey
{
    /// <summary>
    /// JavaScript's <c>text.trim().replace(/\s+/g, ' ').normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()</c>.
    /// </summary>
    public static string Of(string text) =>
        JsText.ToLower(JsText.RemoveMarks(JsText.NormalizeNfd(JsText.TrimAndCollapseSpaces(text))));
}
