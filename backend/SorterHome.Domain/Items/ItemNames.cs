namespace SorterHome.Domain.Items;

/// <summary>The automatic name of a new item.</summary>
public static class ItemNames
{
    /// <summary>
    /// "Item N", where N is the lowest positive number that no item of the container uses. Names are
    /// compared in lower case, like the frontend's <c>nextItemName</c> (<c>toLowerCase()</c>):
    /// "item 1" and "ITEM 1" use 1, but "ıtem 1" (dotless i) does not. This is why it is not
    /// <c>OrdinalIgnoreCase</c>, which would count "ıtem 1" as "Item 1" (it compares in upper case).
    /// </summary>
    public static string Next(IEnumerable<string> usedNames)
    {
        var used = new HashSet<string>(usedNames.Select(JsText.ToLower), StringComparer.Ordinal);
        var n = 1;
        while (used.Contains(JsText.ToLower(NameFor(n))))
        {
            n++;
        }

        return NameFor(n);
    }

    private static string NameFor(int n) => $"Item {n}";
}
