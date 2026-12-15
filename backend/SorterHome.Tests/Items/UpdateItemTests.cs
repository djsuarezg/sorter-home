using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SorterHome.Api.Items;
using SorterHome.Domain.Items;
using SorterHome.Infrastructure.Database;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>PUT /api/items/{id}.</summary>
public sealed class UpdateItemTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_update"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Saves_the_four_fields_and_keeps_the_units_out()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        var client = factory.CreateClient();

        var response = await ItemsApi.PutAsync(
            client,
            item.Id,
            """{"name":" Screws ","quantity":80,"description":" Brass\nSmall ","category":" Hardware "}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new ItemResponse(item.Id, item.ContainerId, "Screws", 80, 20, "Brass\nSmall", "Hardware", null);
        Assert.Equal(expected, await ItemsApi.ReadItemAsync(response));
        Assert.Equal(expected, await ItemsApi.ReadItemAsync(await client.GetAsync(ItemsApi.Url(item.Id), Token)));
    }

    [Theory]
    [InlineData("""{"quantity":1}""")]
    [InlineData("""{"name":null,"quantity":1}""")]
    [InlineData("""{"name":"  ","quantity":1}""")]
    public async Task Always_requires_the_name(string json)
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["name"] = [Item.NameRequired] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Rejects_a_quantity_below_the_units_out_and_changes_nothing()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, """{"name":"Screws","quantity":19}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["quantity"] = ["Quantity can't be lower than the units that are out (20)."] },
            await RoomsApi.ReadErrorsAsync(response));
        var saved = await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id);
        Assert.Equal(("Nails", 100), (saved!.Name, saved.Quantity));
    }

    [Fact]
    public async Task Accepts_a_quantity_equal_to_the_units_out()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, """{"name":"Nails","quantity":20}""");

        Assert.Equal((20, 20), ((await ItemsApi.ReadItemAsync(response)).Quantity, (await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id))!.QuantityOut));
    }

    [Fact]
    public async Task Ignores_the_units_out_the_container_and_the_photo_of_the_body()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        var other = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var json = $$"""{"name":"Nails","quantity":100,"quantityOut":0,"containerId":"{{other.ContainerId}}","photoId":"{{Guid.CreateVersion7()}}"}""";

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id);
        Assert.Equal((item.ContainerId, 20, (Guid?)null), (saved!.ContainerId, saved.QuantityOut, saved.PhotoId));
    }

    [Fact]
    public async Task Empties_a_missing_description_and_category()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, category: "Tools");

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, """{"name":"Nails","quantity":100}""");

        var saved = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(("", ""), (saved.Description, saved.Category));
    }

    [Fact]
    public async Task Saves_the_typed_spelling_when_no_other_item_has_the_category()
    {
        var household = Guid.CreateVersion7();
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, category: "navidad", householdId: household);

        var response = await ItemsApi.PutAsync(
            factory.ForHousehold(household).CreateClient(),
            item.Id,
            """{"name":"Lights","quantity":4,"category":"Navidad"}""");

        Assert.Equal("Navidad", (await ItemsApi.ReadItemAsync(response)).Category);
    }

    [Fact]
    public async Task Reuses_the_spelling_of_another_item_of_any_room()
    {
        var household = Guid.CreateVersion7();
        await ItemsApi.SeedItemAsync(factory.ConnectionString, category: "Navidad", householdId: household);
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: household);

        var response = await ItemsApi.PutAsync(
            factory.ForHousehold(household).CreateClient(),
            item.Id,
            """{"name":"Lights","quantity":4,"category":"NAVIDAD"}""");

        Assert.Equal("Navidad", (await ItemsApi.ReadItemAsync(response)).Category);
    }

    [Fact]
    public async Task Returns_every_error_at_once()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var json = $$"""{"name":"","quantity":10000,"description":"{{new string('a', 501)}}","category":"{{new string('b', 41)}}"}""";

        var response = await ItemsApi.PutAsync(factory.CreateClient(), item.Id, json);

        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["name"] = [Item.NameRequired],
                ["quantity"] = [Item.QuantityOutOfRange],
                ["description"] = [Item.DescriptionTooLong],
                ["category"] = [Item.CategoryTooLong],
            },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_id()
    {
        var response = await ItemsApi.PutAsync(factory.CreateClient(), Guid.CreateVersion7(), """{"name":"Nails","quantity":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_an_item_of_another_household_and_does_not_change_it()
    {
        var theirs = await ItemsApi.SeedItemAsync(factory.ConnectionString, householdId: Guid.CreateVersion7());

        var response = await ItemsApi.PutAsync(factory.CreateClient(), theirs.Id, """{"name":"Mine now","quantity":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Nails", (await ItemsApi.FindSavedAsync(factory.ConnectionString, theirs.Id))!.Name);
    }

    [Fact]
    public async Task Answers_404_when_the_item_is_deleted_between_the_read_and_the_save()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<SorterHomeDbContext>(options =>
                    options.AddInterceptors(new DeleteItemBeforeSaving(factory.ConnectionString, item.Id)))))
            .CreateClient();

        var response = await ItemsApi.PutAsync(client, item.Id, """{"name":"Screws","quantity":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id));
    }

    [Fact]
    public async Task Waits_for_the_container_lock_and_then_checks_the_units_out_of_that_moment()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 0);
        await using var held = await HeldRowLock.TakeContainerAsync(factory.ConnectionString, item.ContainerId);

        var request = ItemsApi.PutAsync(factory.CreateClient(), item.Id, """{"name":"Nails","quantity":30}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        // Another request takes 50 units out before it releases the lock.
        await held.ExecuteAsync($"UPDATE items SET quantity_out = 50 WHERE id = '{item.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["quantity"] = ["Quantity can't be lower than the units that are out (50)."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    /// <summary>
    /// Deletes the item from another connection just before EF saves the change: the same as a
    /// DELETE that arrives while a PUT or an operation is between its read and its save. Deleting an
    /// item does not need the lock of the container, so it does not wait.
    /// </summary>
    internal sealed class DeleteItemBeforeSaving(string connectionString, Guid itemId) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("DELETE FROM items WHERE id = @id", connection);
            command.Parameters.AddWithValue("id", itemId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }
}
