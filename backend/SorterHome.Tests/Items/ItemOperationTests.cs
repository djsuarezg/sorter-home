using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SorterHome.Domain.Items;
using SorterHome.Infrastructure.Database;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>
/// The cases that the four operations of FR-10b share. Each endpoint has its own class
/// (TakeOutItemTests, PutBackItemTests, UseItemInsideTests, UseItemOutTests) that says which
/// operation it is and what it does to an item with quantity 100 and 20 units out; xUnit runs these
/// tests once for each of them, with its own database.
/// </summary>
public abstract class ItemOperationTests(PostgresServer server, string databaseName) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    /// <summary>The last part of the route: "take-out", "put-back", "use-inside" or "use-out".</summary>
    protected abstract string Operation { get; }

    /// <summary>Whether the operation moves units that are inside (take out, use inside) or out (put back, used).</summary>
    protected abstract bool FromInside { get; }

    /// <summary>Quantity and units out after applying the operation with these units to 100 with 20 out.</summary>
    protected abstract (int Quantity, int QuantityOut) After(int units);

    /// <summary>The maximum for an item with quantity 100 and 20 units out.</summary>
    private int Max => FromInside ? 80 : 20;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync(databaseName));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Applies_the_units_and_answers_the_saved_item()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        var client = factory.CreateClient();

        var response = await ItemsApi.OperateAsync(client, item.Id, Operation, """{"units":5}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = After(5);
        var saved = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(expected, (saved.Quantity, saved.QuantityOut));
        Assert.Equal((item.Id, "Nails"), (saved.Id, saved.Name));
        var read = await ItemsApi.ReadItemAsync(await client.GetAsync(ItemsApi.Url(item.Id), Token));
        Assert.Equal(expected, (read.Quantity, read.QuantityOut));
    }

    [Fact]
    public async Task Accepts_the_maximum()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, $$"""{"units":{{Max}}}""");

        var saved = await ItemsApi.ReadItemAsync(response);
        Assert.Equal(After(Max), (saved.Quantity, saved.QuantityOut));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Rejects_units_out_of_the_range_and_changes_nothing(int offset)
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        // offset 1 is one above the maximum; 0 and -1 are below the minimum (1).
        var units = offset == 1 ? Max + 1 : offset;

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, $$"""{"units":{{units}}}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["units"] = [$"Quantity must be a whole number from 1 to {Max}."] },
            await RoomsApi.ReadErrorsAsync(response));
        var saved = await ItemsApi.FindSavedAsync(factory.ConnectionString, item.Id);
        Assert.Equal((100, 20), (saved!.Quantity, saved.QuantityOut));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"units":null}""")]
    public async Task Requires_the_units(string json)
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, json);

        Assert.Equal(
            new Dictionary<string, string[]> { ["units"] = [Item.UnitsRequired] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Says_quantity_must_be_1_when_only_one_unit_can_move()
    {
        // Quantity 2 with 1 out: one unit inside and one out.
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 2, quantityOut: 1);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, """{"units":2}""");

        Assert.Equal(
            new Dictionary<string, string[]> { ["units"] = ["Quantity must be 1."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Says_when_there_are_no_units_to_move()
    {
        // All 5 out (nothing inside), or none out.
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 5, quantityOut: FromInside ? 5 : 0);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, """{"units":1}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["units"] = [FromInside ? Item.NoUnitsInside : Item.NoUnitsOut] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("\"5\"")]
    [InlineData("5.5")]
    [InlineData("true")]
    public async Task Rejects_units_that_are_not_a_whole_json_number_with_the_generic_message(string units)
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, $$"""{"units":{{units}}}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["$.units"] = ["The input was not valid."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Rejects_an_empty_json_body()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, "");

        Assert.Equal(
            new Dictionary<string, string[]> { [""] = ["A non-empty request body is required."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Returns_the_errors_in_the_standard_shape()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, """{"units":0}""");

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(400, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("One or more validation errors occurred.", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_item()
    {
        var response = await ItemsApi.OperateAsync(factory.CreateClient(), Guid.CreateVersion7(), Operation, """{"units":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_an_item_of_another_household_and_does_not_change_it()
    {
        var theirs = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20, householdId: Guid.CreateVersion7());

        var response = await ItemsApi.OperateAsync(factory.CreateClient(), theirs.Id, Operation, """{"units":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var saved = await ItemsApi.FindSavedAsync(factory.ConnectionString, theirs.Id);
        Assert.Equal((100, 20), (saved!.Quantity, saved.QuantityOut));
    }

    [Fact]
    public async Task Answers_404_when_the_item_is_deleted_between_the_read_and_the_save()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<SorterHomeDbContext>(options =>
                    options.AddInterceptors(new UpdateItemTests.DeleteItemBeforeSaving(factory.ConnectionString, item.Id)))))
            .CreateClient();

        var response = await ItemsApi.OperateAsync(client, item.Id, Operation, """{"units":1}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Waits_for_the_container_lock_and_then_uses_the_units_of_that_moment()
    {
        var item = await ItemsApi.SeedItemAsync(factory.ConnectionString, quantity: 100, quantityOut: 20);
        await using var held = await HeldRowLock.TakeContainerAsync(factory.ConnectionString, item.ContainerId);

        var request = ItemsApi.OperateAsync(factory.CreateClient(), item.Id, Operation, """{"units":5}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        // Another request changes the units before it releases the lock: 2 inside, or 2 out.
        await held.ExecuteAsync($"UPDATE items SET quantity_out = {(FromInside ? 98 : 2)} WHERE id = '{item.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["units"] = ["Quantity must be a whole number from 1 to 2."] },
            await RoomsApi.ReadErrorsAsync(response));
    }
}
