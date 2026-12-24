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

    /// <summary>
    /// Whether the name is an automatic name: exactly "Item N" in lower case, where N is a positive
    /// whole number written without leading zeros and not larger than JavaScript's largest safe
    /// integer (9007199254740991). It is the frontend's <c>isDefaultItemName</c>
    /// (frontend/src/app/core/item.model.ts): "item 3" counts; "Item 03", "Item  3", "ıtem 3" and
    /// "Item 9007199254740992" do not. Change both together.
    /// </summary>
    public static bool IsDefault(string name)
    {
        const string prefix = "item ";
        const ulong maxSafeInteger = 9007199254740991;
        var lower = JsText.ToLower(name);
        if (!lower.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = lower[prefix.Length..];
        return digits.Length is > 0 and <= 16
            && digits[0] is >= '1' and <= '9'
            && digits.All(c => c is >= '0' and <= '9')
            && ulong.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) <= maxSafeInteger;
    }

    private static string NameFor(int n) => $"Item {n}";
}
