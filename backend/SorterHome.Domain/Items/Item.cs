using SorterHome.Domain.Containers;
using SorterHome.Domain.Validation;

namespace SorterHome.Domain.Items;

/// <summary>
/// One physical object inside one container. The API creates and changes items only through
/// <see cref="Create"/>, <see cref="Update"/> and the four operations of FR-10b
/// (<see cref="TakeOut"/>, <see cref="PutBack"/>, <see cref="UseInside"/>, <see cref="UseOut"/>),
/// which apply the rules: a name, a quantity from 0 to 9999, the units out from 0 to the quantity,
/// and the limits of the description and the category. Texts are trimmed like the frontend does
/// (<see cref="JsText"/>). The setters stay public for EF Core and for the database tests.
/// </summary>
public sealed class Item
{
    public const int NameMaxLength = 60;
    public const int DescriptionMaxLength = 500;
    public const int CategoryMaxLength = 40;
    public const int QuantityMin = 0;
    public const int QuantityMax = 9999;

    public const string NameRequired = "Item name is required.";
    public const string NameTooLong = "Item name must have at most 60 characters.";
    public const string QuantityRequired = "Quantity is required.";
    public const string QuantityOutOfRange = "Quantity must be a whole number from 0 to 9999.";
    public const string DescriptionTooLong = "Description must have at most 500 characters.";
    public const string CategoryTooLong = "Category must have at most 40 characters.";
    public const string UnitsRequired = "Quantity is required.";
    public const string NoUnitsInside = "No units are inside the container.";
    public const string NoUnitsOut = "No units are out of the container.";

    /// <summary>Created by the application, time ordered (UUID version 7).</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public Guid ContainerId { get; set; }

    public Container? Container { get; set; }

    /// <summary>
    /// The order in which the items were added to their container (the stored order): the highest
    /// position of the container plus one. Deleting an item leaves a gap; nothing is renumbered.
    /// </summary>
    public int Position { get; set; }

    public string Name { get; set; } = "";

    /// <summary>The total the user owns: the units inside plus the units out.</summary>
    public int Quantity { get; set; }

    /// <summary>The units out of the container, from 0 to <see cref="Quantity"/>.</summary>
    public int QuantityOut { get; set; }

    /// <summary>Empty when the item has no description.</summary>
    public string Description { get; set; } = "";

    /// <summary>Empty when the item has no category.</summary>
    public string Category { get; set; } = "";

    /// <summary>The photo of the item, or null when it has none (photos come in step 5.5).</summary>
    public Guid? PhotoId { get; set; }

    /// <summary>
    /// <see cref="TextKey"/> of the name, for the search (step 5.4c). Like the other search fields
    /// below, it is not part of the rules: the database layer sets it on every save
    /// (<see cref="SearchKeys.Apply"/>), so it never has to be set by hand.
    /// </summary>
    public string NameKey { get; set; } = "";

    /// <summary><see cref="TextKey"/> of the description, for the search.</summary>
    public string DescriptionKey { get; set; } = "";

    /// <summary><see cref="TextKey"/> of the category: "" means no category (FR-11 "No category").</summary>
    public string CategoryKey { get; set; } = "";

    /// <summary>Whether the name is an automatic name ("Item 3"): the filter "To complete" (FR-11).</summary>
    public bool HasDefaultName { get; set; }

    /// <summary>
    /// The version of the rules that computed the search fields (<see cref="SearchKeys.CurrentVersion"/>).
    /// A lower version means the fields must be computed again.
    /// </summary>
    public int SearchKeysVersion { get; set; }

    /// <summary>The units inside the container: the total minus the units out.</summary>
    public int UnitsInside => Quantity - QuantityOut;

    /// <summary>The error of a quantity below the units out (FR-10), with their number.</summary>
    public static string QuantityBelowOut(int quantityOut) =>
        $"Quantity can't be lower than the units that are out ({quantityOut}).";

    /// <summary>The error of units out of their range, like the frontend's form of take out, put back and used.</summary>
    public static string UnitsOutOfRange(int max) =>
        max == 1 ? "Quantity must be 1." : $"Quantity must be a whole number from 1 to {max}.";

    /// <summary>
    /// A new item at <paramref name="position"/> of the container, with no units out and no photo.
    /// When <paramref name="name"/> is null it gets the automatic name (<see cref="ItemNames.Next"/>,
    /// from <paramref name="namesInContainer"/>); otherwise it is trimmed, required and at most 60
    /// characters. The quantity is required. The description and the category may be null (empty).
    /// The category reuses the spelling of <paramref name="categoriesInUse"/> (the categories of the
    /// household). Returns every rule the input breaks.
    /// </summary>
    public static Result<Item> Create(
        Container container,
        int position,
        IEnumerable<string> namesInContainer,
        IEnumerable<string> categoriesInUse,
        string? name,
        int? quantity,
        string? description,
        string? category)
    {
        var errors = new List<ValidationError>();
        var finalName = name is null ? ItemNames.Next(namesInContainer) : CheckName(name, errors);
        CheckQuantity(quantity, errors);
        var finalDescription = CheckDescription(description, errors);
        var cleanedCategory = CheckCategory(category, errors);
        if (errors.Count > 0)
        {
            return Result<Item>.Failure(errors);
        }

        return Result<Item>.Success(new Item
        {
            ContainerId = container.Id,
            Position = position,
            Name = finalName,
            Quantity = quantity!.Value,
            QuantityOut = 0,
            Description = finalDescription,
            Category = Categories.Canonical(cleanedCategory, categoriesInUse),
        });
    }

    /// <summary>
    /// Changes the name, the quantity (the total), the description and the category. The units out
    /// and the photo do not change, so the quantity cannot be lower than the units out. The name is
    /// always required. <paramref name="categoriesOfOtherItems"/> are the categories of every other
    /// item of the household: when one of them is the same category its spelling is reused,
    /// otherwise what was typed is saved. Returns every rule broken; when there is any, nothing
    /// changes.
    /// </summary>
    public IReadOnlyList<ValidationError> Update(
        IEnumerable<string> categoriesOfOtherItems,
        string? name,
        int? quantity,
        string? description,
        string? category)
    {
        var errors = new List<ValidationError>();
        var trimmed = CheckName(name, errors);
        if (CheckQuantity(quantity, errors) && quantity < QuantityOut)
        {
            errors.Add(new ValidationError(nameof(Quantity), QuantityBelowOut(QuantityOut)));
        }

        var finalDescription = CheckDescription(description, errors);
        var cleanedCategory = CheckCategory(category, errors);
        if (errors.Count > 0)
        {
            return errors;
        }

        Name = trimmed;
        Quantity = quantity!.Value;
        Description = finalDescription;
        Category = Categories.Canonical(cleanedCategory, categoriesOfOtherItems);
        return [];
    }

    /// <summary>Take out: from 1 to the units inside go out; the quantity does not change.</summary>
    public IReadOnlyList<ValidationError> TakeOut(int? units) =>
        Change(units, UnitsInside, NoUnitsInside, n => QuantityOut += n);

    /// <summary>Mark as used from inside: from 1 to the units inside are used; the units out do not change.</summary>
    public IReadOnlyList<ValidationError> UseInside(int? units) =>
        Change(units, UnitsInside, NoUnitsInside, n => Quantity -= n);

    /// <summary>Put back: from 1 to the units out return to the container.</summary>
    public IReadOnlyList<ValidationError> PutBack(int? units) =>
        Change(units, QuantityOut, NoUnitsOut, n => QuantityOut -= n);

    /// <summary>Used: from 1 to the units out will not return; the quantity and the units out go down.</summary>
    public IReadOnlyList<ValidationError> UseOut(int? units) =>
        Change(units, QuantityOut, NoUnitsOut, n =>
        {
            Quantity -= n;
            QuantityOut -= n;
        });

    /// <summary>
    /// Checks the units of an operation against its maximum (the units inside or the units out)
    /// and applies it only when they are valid. With no units to move, that is the error.
    /// </summary>
    private static IReadOnlyList<ValidationError> Change(int? units, int max, string noUnits, Action<int> apply)
    {
        if (max == 0)
        {
            return [new ValidationError("Units", noUnits)];
        }

        if (units is null)
        {
            return [new ValidationError("Units", UnitsRequired)];
        }

        if (units < 1 || units > max)
        {
            return [new ValidationError("Units", UnitsOutOfRange(max))];
        }

        apply(units.Value);
        return [];
    }

    private static string CheckName(string? name, List<ValidationError> errors)
    {
        var trimmed = JsText.Trim(name ?? "");
        if (trimmed.Length == 0)
        {
            errors.Add(new ValidationError(nameof(Name), NameRequired));
        }
        else if (trimmed.Length > NameMaxLength)
        {
            errors.Add(new ValidationError(nameof(Name), NameTooLong));
        }

        return trimmed;
    }

    /// <summary>Returns whether the quantity is valid.</summary>
    private static bool CheckQuantity(int? quantity, List<ValidationError> errors)
    {
        if (quantity is null)
        {
            errors.Add(new ValidationError(nameof(Quantity), QuantityRequired));
            return false;
        }

        if (quantity < QuantityMin || quantity > QuantityMax)
        {
            errors.Add(new ValidationError(nameof(Quantity), QuantityOutOfRange));
            return false;
        }

        return true;
    }

    /// <summary>Trimmed at both ends only: the line breaks inside are kept.</summary>
    private static string CheckDescription(string? description, List<ValidationError> errors)
    {
        var trimmed = JsText.Trim(description ?? "");
        if (trimmed.Length > DescriptionMaxLength)
        {
            errors.Add(new ValidationError(nameof(Description), DescriptionTooLong));
        }

        return trimmed;
    }

    /// <summary>The limit is checked on the cleaned text the user sent, before any spelling is reused.</summary>
    private static string CheckCategory(string? category, List<ValidationError> errors)
    {
        var cleaned = Categories.Clean(category);
        if (cleaned.Length > CategoryMaxLength)
        {
            errors.Add(new ValidationError(nameof(Category), CategoryTooLong));
        }

        return cleaned;
    }
}
