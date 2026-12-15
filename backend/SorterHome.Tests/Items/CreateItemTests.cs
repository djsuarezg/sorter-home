using System.Net;
using System.Text;
using SorterHome.Api.Items;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Items;
using SorterHome.Tests.Api;
using SorterHome.Tests.Containers;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>POST /api/containers/{containerId}/items.</summary>
public sealed class CreateItemTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_create"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Creates_an_item_with_a_location_that_leads_to_it()
    {
        var container = await SeedContainerAsync();
        var client = factory.CreateClient();

        var response = await ItemsApi.PostAsync(
            client,
            container.Id,
            """{"name":"  Nails ","quantity":100,"description":" Steel\nGalvanized ","category":" Tools "}""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(new ItemResponse(item.Id, container.Id, "Nails", 100, 0, "Steel\nGalvanized", "Tools", null), item);
        Assert.Equal(7, item.Id.Version);
        Assert.Equal($"http://localhost/api/items/{item.Id}", response.Headers.Location?.ToString());
        Assert.Equal(item, await ItemsApi.ReadItemAsync(await client.GetAsync(response.Headers.Location, Token)));
    }

    [Fact]
    public async Task Puts_a_new_item_after_the_highest_position()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        TestData.Item(container, position: 0);
        TestData.Item(container, position: 4);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Screws","quantity":1}""");

        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(5, (await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id))!.Position);
    }

    [Fact]
    public async Task Puts_the_first_item_at_position_0()
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Screws","quantity":1}""");

        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(0, (await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id))!.Position);
    }

    [Fact]
    public async Task Gives_the_automatic_name_with_gaps_and_ignoring_case()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        TestData.Item(container, position: 0).Name = "item 1";
        TestData.Item(container, position: 1).Name = "ITEM 3";
        var other = TestData.Container(room);
        other.XMm = 1000;
        TestData.Item(other).Name = "Item 2";
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var client = factory.CreateClient();

        var first = await ItemsApi.PostAsync(client, container.Id, """{"quantity":1}""");
        var second = await ItemsApi.PostAsync(client, container.Id, """{"name":null,"quantity":1}""");

        Assert.Equal("Item 2", (await ItemsApi.ReadItemAsync(first)).Name);
        Assert.Equal("Item 4", (await ItemsApi.ReadItemAsync(second)).Name);
    }

    [Theory]
    [InlineData("\"\"", Item.NameRequired)]
    [InlineData("\"   \"", Item.NameRequired)]
    [InlineData("\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", Item.NameTooLong)]
    public async Task Rejects_a_name_that_comes_and_is_not_valid(string name, string message)
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, $$"""{"name":{{name}},"quantity":1}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["name"] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("""{"name":"Nails"}""", Item.QuantityRequired)]
    [InlineData("""{"name":"Nails","quantity":null}""", Item.QuantityRequired)]
    [InlineData("""{"name":"Nails","quantity":-1}""", Item.QuantityOutOfRange)]
    [InlineData("""{"name":"Nails","quantity":10000}""", Item.QuantityOutOfRange)]
    public async Task Requires_a_quantity_from_0_to_9999(string json, string message)
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, json);

        Assert.Equal(new Dictionary<string, string[]> { ["quantity"] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9999)]
    public async Task Accepts_the_limits_of_the_quantity(int quantity)
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, $$"""{"name":"Nails","quantity":{{quantity}}}""");

        Assert.Equal(quantity, (await ItemsApi.ReadItemAsync(response)).Quantity);
    }

    [Fact]
    public async Task Accepts_500_characters_of_description_and_40_of_category_and_rejects_more()
    {
        var container = await SeedContainerAsync();
        var client = factory.CreateClient();

        var fits = await ItemsApi.PostAsync(
            client,
            container.Id,
            $$"""{"name":"Nails","quantity":1,"description":" {{new string('a', 500)}} ","category":"{{new string('b', 40)}}"}""");
        var tooLong = await ItemsApi.PostAsync(
            client,
            container.Id,
            $$"""{"name":"Nails","quantity":1,"description":"{{new string('a', 501)}}","category":"{{new string('b', 41)}}"}""");

        Assert.Equal(HttpStatusCode.Created, fits.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["description"] = [Item.DescriptionTooLong],
                ["category"] = [Item.CategoryTooLong],
            },
            await RoomsApi.ReadErrorsAsync(tooLong));
    }

    [Fact]
    public async Task Leaves_a_missing_description_and_category_empty()
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Nails","quantity":1,"category":null}""");

        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(("", ""), (item.Description, item.Category));
    }

    [Fact]
    public async Task Reuses_the_spelling_of_a_category_of_another_room()
    {
        await ItemsApi.SeedItemAsync(factory.ConnectionString, category: "Jardín");
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Rake","quantity":1,"category":"  JARDIN "}""");

        Assert.Equal("Jardín", (await ItemsApi.ReadItemAsync(response)).Category);
    }

    [Fact]
    public async Task Does_not_reuse_a_category_of_another_household()
    {
        await ItemsApi.SeedItemAsync(factory.ConnectionString, category: "JARDÍN", householdId: Guid.CreateVersion7());
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Rake","quantity":1,"category":"  garden   tools "}""");

        Assert.Equal("garden tools", (await ItemsApi.ReadItemAsync(response)).Category);
    }

    [Fact]
    public async Task Returns_every_error_in_the_standard_shape_and_adds_nothing()
    {
        var container = await SeedContainerAsync();
        var json = $$"""{"name":" ","quantity":10000,"description":"{{new string('a', 501)}}","category":"{{new string('b', 41)}}"}""";

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["name"] = [Item.NameRequired],
                ["quantity"] = [Item.QuantityOutOfRange],
                ["description"] = [Item.DescriptionTooLong],
                ["category"] = [Item.CategoryTooLong],
            },
            await RoomsApi.ReadErrorsAsync(response));
        Assert.Equal(0, await CountItemsAsync(container.Id));
    }

    [Theory]
    [InlineData("\"5\"")]
    [InlineData("5.5")]
    [InlineData("10000000000")]
    public async Task Rejects_a_quantity_that_is_not_a_whole_json_number_of_the_int_range(string quantity)
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, $$"""{"name":"Nails","quantity":{{quantity}}}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["$.quantity"], (await RoomsApi.ReadErrorsAsync(response)).Keys);
    }

    [Fact]
    public async Task Rejects_an_empty_json_body()
    {
        var container = await SeedContainerAsync();

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, "");

        Assert.Equal(
            new Dictionary<string, string[]> { [""] = ["A non-empty request body is required."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Rejects_a_body_that_is_not_json()
    {
        var container = await SeedContainerAsync();
        var content = new StringContent("Nails", Encoding.UTF8, "text/plain");

        var response = await factory.CreateClient().PostAsync(ItemsApi.ContainerUrl(container.Id), content, Token);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Ignores_the_units_out_the_photo_the_container_and_the_id_of_the_body()
    {
        var container = await SeedContainerAsync();
        var other = await SeedContainerAsync();
        var id = Guid.CreateVersion7();
        var json = $$"""{"name":"Nails","quantity":10,"quantityOut":5,"photoId":"{{Guid.CreateVersion7()}}","containerId":"{{other.Id}}","id":"{{id}}"}""";

        var response = await ItemsApi.PostAsync(factory.CreateClient(), container.Id, json);

        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal((container.Id, 0, (Guid?)null), (item.ContainerId, item.QuantityOut, item.PhotoId));
        Assert.NotEqual(id, item.Id);
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_container()
    {
        var response = await ItemsApi.PostAsync(factory.CreateClient(), Guid.CreateVersion7(), """{"name":"Nails","quantity":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_a_container_of_another_household_and_adds_nothing()
    {
        var room = TestData.Room(Guid.CreateVersion7());
        var theirs = TestData.Container(room);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var response = await ItemsApi.PostAsync(factory.CreateClient(), theirs.Id, """{"name":"Nails","quantity":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountItemsAsync(theirs.Id));
    }

    [Fact]
    public async Task Updates_the_item_counts_of_the_container_and_the_room()
    {
        var container = await SeedContainerAsync();
        var client = factory.CreateClient();

        await ItemsApi.PostAsync(client, container.Id, """{"name":"Nails","quantity":500}""");
        await ItemsApi.PostAsync(client, container.Id, """{"name":"Screws","quantity":900}""");

        var saved = await ContainersApi.ReadContainerAsync(await client.GetAsync(ContainersApi.Url(container.Id), Token));
        var room = await RoomsApi.ReadRoomAsync(await client.GetAsync($"{RoomsApi.Url}/{container.RoomId}", Token));
        Assert.Equal((2, 2), (saved.ItemCount, room.ItemCount));
    }

    [Fact]
    public async Task Waits_for_the_container_lock_and_then_takes_the_next_position()
    {
        var container = await SeedContainerAsync();
        await using var held = await HeldRowLock.TakeContainerAsync(factory.ConnectionString, container.Id);

        var request = ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Screws","quantity":1}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        // Another request adds an item at position 0 before it releases the lock.
        await held.ExecuteAsync(
            "INSERT INTO items (id, container_id, position, name, quantity, quantity_out, description, category) "
            + $"VALUES ('{Guid.CreateVersion7()}', '{container.Id}', 0, 'Nails', 1, 0, '', '')");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var item = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(1, (await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id))!.Position);
    }

    [Fact]
    public async Task Answers_404_when_the_container_is_deleted_while_it_waits_for_the_lock()
    {
        var container = await SeedContainerAsync();
        await using var held = await HeldRowLock.TakeContainerAsync(factory.ConnectionString, container.Id);

        var request = ItemsApi.PostAsync(factory.CreateClient(), container.Id, """{"name":"Screws","quantity":1}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        await held.ExecuteAsync($"DELETE FROM containers WHERE id = '{container.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountItemsAsync(container.Id));
    }

    private async Task<Container> SeedContainerAsync()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return container;
    }

    private Task<int> CountItemsAsync(Guid containerId) =>
        ContainersApi.CountAsync(
            factory.ConnectionString,
            $"SELECT count(*)::int AS \"Value\" FROM items WHERE container_id = {containerId}");
}
