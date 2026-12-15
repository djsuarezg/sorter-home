using SorterHome.Domain.Containers;
using SorterHome.Domain.Items;
using SorterHome.Domain.Validation;

namespace SorterHome.Tests.Items;

/// <summary>The rules of an item, in the Domain alone: no database, no API.</summary>
public sealed class ItemTests
{
    private static readonly Container Container = new() { TypeId = "tough-box-27-gal", Name = "Container 1" };

    [Fact]
    public void Create_sets_every_field_with_no_units_out_and_no_photo()
    {
        var result = Item.Create(Container, 3, [], [], " Nails ", 100, " Steel, 5 cm ", " Tools ");

        Assert.Empty(result.Errors);
        var item = Assert.IsType<Item>(result.Value);
        Assert.Equal(7, item.Id.Version);
        Assert.Equal(
            (Container.Id, 3, "Nails", 100, 0, "Steel, 5 cm", "Tools", (Guid?)null),
            (item.ContainerId, item.Position, item.Name, item.Quantity, item.QuantityOut, item.Description, item.Category, item.PhotoId));
    }

    [Fact]
    public void Create_gives_the_automatic_name_when_the_name_is_null()
    {
        var item = Item.Create(Container, 0, ["Item 1", "item 2"], [], null, 1, null, null).Value!;

        Assert.Equal("Item 3", item.Name);
    }

    [Theory]
    [InlineData("", Item.NameRequired)]
    [InlineData("   ", Item.NameRequired)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Item.NameTooLong)]
    public void Create_rejects_a_name_that_comes_and_is_not_valid(string name, string message)
    {
        Assert.Equal([new ValidationError("Name", message)], Item.Create(Container, 0, [], [], name, 1, null, null).Errors);
    }

    [Fact]
    public void Create_accepts_60_characters_after_trimming()
    {
        Assert.Equal(60, Item.Create(Container, 0, [], [], "  " + new string('a', 60) + " ", 1, null, null).Value!.Name.Length);
    }

    [Theory]
    [InlineData(null, Item.QuantityRequired)]
    [InlineData(-1, Item.QuantityOutOfRange)]
    [InlineData(10000, Item.QuantityOutOfRange)]
    public void Create_requires_a_quantity_from_0_to_9999(int? quantity, string message)
    {
        Assert.Equal([new ValidationError("Quantity", message)], Item.Create(Container, 0, [], [], "Nails", quantity, null, null).Errors);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9999)]
    public void Create_accepts_the_limits_of_the_quantity(int quantity)
    {
        Assert.Equal(quantity, Item.Create(Container, 0, [], [], "Nails", quantity, null, null).Value!.Quantity);
    }

    [Fact]
    public void Create_keeps_the_line_breaks_inside_the_description_and_counts_after_trimming()
    {
        var description = "\n " + new string('a', 249) + "\n\n" + new string('b', 249) + " \n";

        var item = Item.Create(Container, 0, [], [], "Nails", 1, description, null).Value!;

        Assert.Equal(new string('a', 249) + "\n\n" + new string('b', 249), item.Description);
        Assert.Equal(500, item.Description.Length);
    }

    [Fact]
    public void Create_rejects_a_description_of_501_characters()
    {
        Assert.Equal(
            [new ValidationError("Description", Item.DescriptionTooLong)],
            Item.Create(Container, 0, [], [], "Nails", 1, new string('a', 501), null).Errors);
    }

    [Fact]
    public void Create_counts_the_category_once_cleaned()
    {
        var forty = new string('a', 20) + "    " + new string('b', 19);

        Assert.Equal(40, Item.Create(Container, 0, [], [], "Nails", 1, null, forty).Value!.Category.Length);
        Assert.Equal(
            [new ValidationError("Category", Item.CategoryTooLong)],
            Item.Create(Container, 0, [], [], "Nails", 1, null, new string('a', 41)).Errors);
    }

    [Fact]
    public void Create_reuses_the_spelling_of_a_category_in_use()
    {
        Assert.Equal("Jardín", Item.Create(Container, 0, [], ["Jardín"], "Rake", 1, null, "  jardin ").Value!.Category);
    }

    [Fact]
    public void Create_returns_every_error_at_once()
    {
        var result = Item.Create(Container, 0, [], [], " ", 10000, new string('a', 501), new string('a', 41));

        Assert.Null(result.Value);
        Assert.Equal(
            [
                new ValidationError("Name", Item.NameRequired),
                new ValidationError("Quantity", Item.QuantityOutOfRange),
                new ValidationError("Description", Item.DescriptionTooLong),
                new ValidationError("Category", Item.CategoryTooLong),
            ],
            result.Errors);
    }

    [Fact]
    public void Update_changes_the_four_fields_and_keeps_the_units_out()
    {
        var item = NewItem(100, 20);

        var errors = item.Update([], " Screws ", 80, " Brass ", " Tools ");

        Assert.Empty(errors);
        Assert.Equal(("Screws", 80, 20, "Brass", "Tools"), (item.Name, item.Quantity, item.QuantityOut, item.Description, item.Category));
    }

    [Fact]
    public void Update_always_requires_the_name()
    {
        Assert.Equal([new ValidationError("Name", Item.NameRequired)], NewItem(1, 0).Update([], null, 1, null, null));
    }

    [Fact]
    public void Update_empties_a_missing_description_and_category()
    {
        var item = NewItem(1, 0);

        item.Update([], "Nails", 1, null, null);

        Assert.Equal(("", ""), (item.Description, item.Category));
    }

    [Fact]
    public void Update_rejects_a_quantity_below_the_units_out_and_accepts_the_same_number()
    {
        var item = NewItem(100, 20);

        Assert.Equal(
            [new ValidationError("Quantity", "Quantity can't be lower than the units that are out (20).")],
            item.Update([], "Nails", 19, null, null));
        Assert.Equal(100, item.Quantity);
        Assert.Empty(item.Update([], "Nails", 20, null, null));
        Assert.Equal(20, item.Quantity);
    }

    [Fact]
    public void Update_gives_only_the_range_error_for_a_quantity_out_of_range()
    {
        Assert.Equal(
            [new ValidationError("Quantity", Item.QuantityOutOfRange)],
            NewItem(100, 20).Update([], "Nails", -1, null, null));
    }

    [Fact]
    public void Update_saves_the_typed_spelling_when_no_other_item_uses_the_category()
    {
        var item = NewItem(1, 0);
        item.Category = "navidad";

        item.Update([], "Lights", 1, null, "Navidad");

        Assert.Equal("Navidad", item.Category);
    }

    [Fact]
    public void Update_reuses_the_spelling_of_the_other_items()
    {
        var item = NewItem(1, 0);

        item.Update(["Navidad"], "Lights", 1, null, "NAVIDAD");

        Assert.Equal("Navidad", item.Category);
    }

    [Fact]
    public void Update_changes_nothing_when_a_rule_is_broken()
    {
        var item = NewItem(100, 0);

        item.Update([], "Screws", 10000, "New", "New");

        Assert.Equal(("Nails", 100, "", ""), (item.Name, item.Quantity, item.Description, item.Category));
    }

    [Fact]
    public void TakeOut_moves_units_out_and_keeps_the_quantity()
    {
        var item = NewItem(100, 20);

        Assert.Empty(item.TakeOut(80));
        Assert.Equal((100, 100), (item.Quantity, item.QuantityOut));
    }

    [Fact]
    public void UseInside_lowers_the_quantity_and_keeps_the_units_out()
    {
        var item = NewItem(100, 20);

        Assert.Empty(item.UseInside(15));
        Assert.Equal((85, 20), (item.Quantity, item.QuantityOut));
    }

    [Fact]
    public void PutBack_returns_units_out()
    {
        var item = NewItem(100, 20);

        Assert.Empty(item.PutBack(5));
        Assert.Equal((100, 15), (item.Quantity, item.QuantityOut));
    }

    [Fact]
    public void UseOut_lowers_the_quantity_and_the_units_out()
    {
        var item = NewItem(100, 20);

        Assert.Empty(item.UseOut(15));
        Assert.Equal((85, 5), (item.Quantity, item.QuantityOut));
    }

    [Theory]
    [InlineData("take-out", 81, "Quantity must be a whole number from 1 to 80.")]
    [InlineData("use-inside", 0, "Quantity must be a whole number from 1 to 80.")]
    [InlineData("put-back", 21, "Quantity must be a whole number from 1 to 20.")]
    [InlineData("use-out", -1, "Quantity must be a whole number from 1 to 20.")]
    [InlineData("take-out", null, Item.UnitsRequired)]
    [InlineData("put-back", null, Item.UnitsRequired)]
    public void An_operation_rejects_units_out_of_its_range_and_changes_nothing(string operation, int? units, string message)
    {
        var item = NewItem(100, 20);

        Assert.Equal([new ValidationError("Units", message)], Apply(item, operation, units));
        Assert.Equal((100, 20), (item.Quantity, item.QuantityOut));
    }

    [Theory]
    [InlineData("take-out")]
    [InlineData("use-inside")]
    [InlineData("put-back")]
    [InlineData("use-out")]
    public void An_operation_accepts_its_maximum(string operation)
    {
        var item = NewItem(100, 20);

        Assert.Empty(Apply(item, operation, operation is "take-out" or "use-inside" ? 80 : 20));
    }

    [Theory]
    [InlineData("take-out", 2, 1)]
    [InlineData("put-back", 1, 1)]
    public void An_operation_says_quantity_must_be_1_when_the_maximum_is_1(string operation, int quantity, int quantityOut)
    {
        Assert.Equal(
            [new ValidationError("Units", "Quantity must be 1.")],
            Apply(NewItem(quantity, quantityOut), operation, 2));
    }

    [Theory]
    [InlineData("take-out", Item.NoUnitsInside)]
    [InlineData("use-inside", Item.NoUnitsInside)]
    public void An_operation_from_inside_says_when_no_units_are_inside(string operation, string message)
    {
        Assert.Equal([new ValidationError("Units", message)], Apply(NewItem(5, 5), operation, 1));
    }

    [Theory]
    [InlineData("put-back", Item.NoUnitsOut)]
    [InlineData("use-out", Item.NoUnitsOut)]
    public void An_operation_from_out_says_when_no_units_are_out(string operation, string message)
    {
        Assert.Equal([new ValidationError("Units", message)], Apply(NewItem(5, 0), operation, null));
    }

    [Fact]
    public void Using_every_unit_leaves_the_item_with_quantity_0()
    {
        var item = NewItem(4, 4);

        Assert.Empty(item.UseOut(4));
        Assert.Equal((0, 0), (item.Quantity, item.QuantityOut));
    }

    private static Item NewItem(int quantity, int quantityOut)
    {
        var item = Item.Create(Container, 0, [], [], "Nails", quantity, null, null).Value!;
        item.QuantityOut = quantityOut;
        return item;
    }

    private static IReadOnlyList<ValidationError> Apply(Item item, string operation, int? units) => operation switch
    {
        "take-out" => item.TakeOut(units),
        "use-inside" => item.UseInside(units),
        "put-back" => item.PutBack(units),
        "use-out" => item.UseOut(units),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}
