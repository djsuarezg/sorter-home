using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using SorterHome.Api.Items;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>GET /api/containers/{containerId}/items and GET /api/items/{id}.</summary>
public sealed class GetItemsTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_get"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Lists_the_items_of_the_container_in_the_stored_order()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        var last = TestData.Item(container, position: 7);
        last.Name = "Zip ties";
        last.Category = "Tools";
        last.Description = "Black";
        var first = TestData.Item(container, position: 0);
        first.Name = "Nails";
        var middle = TestData.Item(container, position: 3);
        middle.Name = "Hammer";
        middle.QuantityOut = 0;
        var other = TestData.Container(room);
        other.XMm = 1000;
        TestData.Item(other);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var response = await factory.CreateClient().GetAsync(ItemsApi.ContainerUrl(container.Id), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [
                new ItemResponse(first.Id, container.Id, "Nails", 100, 20, "", "", null),
                new ItemResponse(middle.Id, container.Id, "Hammer", 100, 0, "", "", null),
                new ItemResponse(last.Id, container.Id, "Zip ties", 100, 20, "Black", "Tools", null),
            ],
            await ItemsApi.ReadItemsAsync(response));
    }

    [Fact]
    public async Task Does_not_return_the_position()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);

        var json = await factory.CreateClient().GetStringAsync(ItemsApi.Url(item.Id), Token);

        Assert.DoesNotContain("position", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"photoId\":null", json);
    }

    [Fact]
    public async Task Lists_nothing_for_an_empty_container()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var response = await factory.CreateClient().GetAsync(ItemsApi.ContainerUrl(container.Id), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_container()
    {
        var response = await factory.CreateClient().GetAsync(ItemsApi.ContainerUrl(Guid.CreateVersion7()), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Answers_404_for_a_container_of_another_household()
    {
        var theirs = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: Guid.CreateVersion7());

        var response = await factory.CreateClient().GetAsync(ItemsApi.ContainerUrl(theirs.ContainerId), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Gets_one_item()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 7, quantityOut: 2, category: "Jardín");

        var response = await factory.CreateClient().GetAsync(ItemsApi.Url(item.Id), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new ItemResponse(item.Id, item.ContainerId, "Nails", 7, 2, "", "Jardín", null),
            await ItemsApi.ReadItemAsync(response));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_item()
    {
        var response = await factory.CreateClient().GetAsync(ItemsApi.Url(Guid.CreateVersion7()), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_an_item_of_another_household()
    {
        var theirs = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: Guid.CreateVersion7());

        var response = await factory.CreateClient().GetAsync(ItemsApi.Url(theirs.Id), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/items/nails")]
    [InlineData("/api/containers/box/items")]
    public async Task Answers_404_when_an_id_is_not_a_uuid(string url)
    {
        var response = await factory.CreateClient().GetAsync(url, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Lists_with_one_query_limited_to_the_household_in_the_stored_order()
    {
        var household = Guid.CreateVersion7();
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: household);
        var sql = new SqlCapture();
        var client = factory.ForHousehold(household)
            .WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(sql)))
            .CreateClient();

        var response = await client.GetAsync(ItemsApi.ContainerUrl(item.ContainerId), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The first command only checks that the container exists; the second is the list.
        Assert.Equal(2, sql.Commands.Count);
        var list = sql.Commands[1];
        TestContext.Current.TestOutputHelper?.WriteLine(list);
        Assert.Contains("household_id", list);
        Assert.Contains("ORDER BY i.position", list);
    }
}
