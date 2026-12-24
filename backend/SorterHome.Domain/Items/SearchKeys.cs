namespace SorterHome.Domain.Items;

/// <summary>
/// The fields of an item that the search reads (step 5.4c): the keys of its texts, computed with
/// <see cref="TextKey"/> like the frontend does, and whether its name is an automatic name. They are
/// stored so that the search can run in the database; the database layer computes them on every
/// save, and a background task computes them for the rows saved with an older version.
/// </summary>
public static class SearchKeys
{
    /// <summary>
    /// The version of these rules. Raise it when <see cref="TextKey"/>, <see cref="JsText"/> or
    /// <see cref="ItemNames.IsDefault"/> change, so the rows saved before are computed again.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>Sets the search fields of the item from its name, description and category.</summary>
    public static void Apply(Item item)
    {
        var keys = For(item.Name, item.Description, item.Category);
        item.NameKey = keys.NameKey;
        item.DescriptionKey = keys.DescriptionKey;
        item.CategoryKey = keys.CategoryKey;
        item.HasDefaultName = keys.HasDefaultName;
        item.SearchKeysVersion = CurrentVersion;
    }

    /// <summary>The search fields of these texts.</summary>
    public static ItemSearchFields For(string name, string description, string category) => new(
        TextKey.Of(name),
        TextKey.Of(description),
        TextKey.Of(category),
        ItemNames.IsDefault(name));
}

/// <summary>The search fields of one item.</summary>
public sealed record ItemSearchFields(string NameKey, string DescriptionKey, string CategoryKey, bool HasDefaultName);
