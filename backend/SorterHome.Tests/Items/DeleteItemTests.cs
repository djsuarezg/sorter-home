using System.Net;
using SorterHome.Tests.Api;
using SorterHome.Tests.Containers;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>DELETE /api/items/{id}.</summary>
public sealed class DeleteItemTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_delete"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Deletes_the_item_and_answers_204_with_no_body()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var client = factory.CreateClient();

        var response = await client.DeleteAsync(ItemsApi.Url(item.Id), Token);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ItemsApi.Url(item.Id), Token)).StatusCode);
    }

    [Fact]
    public async Task Leaves_a_gap_in_the_positions_and_the_next_item_goes_after_the_highest()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        var first = TestData.Item(container, position: 0);
        var middle = TestData.Item(container, position: 1);
        var last = TestData.Item(container, position: 2);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var client = factory.CreateClient();

        await client.DeleteAsync(ItemsApi.Url(middle.Id), Token);
        var added = await ItemsApi.ReadItemAsync(await ItemsApi.PostAsync(client, container.Id, """{"name":"Screws","quantity":1}"""));

        Assert.Equal(0, (await ItemsApi.FindSavedAsync(factory.ConnectionString, first.Id))!.Position);
        Assert.Equal(2, (await ItemsApi.FindSavedAsync(factory.ConnectionString, last.Id))!.Position);
        Assert.Equal(3, (await ItemsApi.FindSavedAsync(factory.ConnectionString, added.Id))!.Position);
        var list = await ItemsApi.ReadItemsAsync(await client.GetAsync(ItemsApi.ContainerUrl(container.Id), Token));
        Assert.Equal([first.Id, last.Id, added.Id], list.Select(item => item.Id));
    }

    [Fact]
    public async Task Lowers_the_item_counts_of_the_container_and_the_room()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        var deleted = TestData.Item(container, position: 0);
        TestData.Item(container, position: 1);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var client = factory.CreateClient();

        await client.DeleteAsync(ItemsApi.Url(deleted.Id), Token);

        var saved = await ContainersApi.ReadContainerAsync(await client.GetAsync(ContainersApi.Url(container.Id), Token));
        var savedRoom = await RoomsApi.ReadRoomAsync(await client.GetAsync($"{RoomsApi.Url}/{room.Id}", Token));
        Assert.Equal((1, 1), (saved.ItemCount, savedRoom.ItemCount));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_id()
    {
        var response = await factory.CreateClient().DeleteAsync(ItemsApi.Url(Guid.CreateVersion7()), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_an_item_of_another_household_and_keeps_it()
    {
        var theirs = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: Guid.CreateVersion7());

        var response = await factory.CreateClient().DeleteAsync(ItemsApi.Url(theirs.Id), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotNull(await ItemsApi.FindSavedAsync(factory.ConnectionString, theirs.Id));
    }

    [Fact]
    public async Task A_second_delete_answers_404()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var client = factory.CreateClient();
        await client.DeleteAsync(ItemsApi.Url(item.Id), Token);

        var response = await client.DeleteAsync(ItemsApi.Url(item.Id), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_the_container_deletes_its_items()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var client = factory.CreateClient();

        await client.DeleteAsync(ContainersApi.Url(item.ContainerId), Token);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(ItemsApi.Url(item.Id), Token)).StatusCode);
        Assert.Null(await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id));
    }
}
