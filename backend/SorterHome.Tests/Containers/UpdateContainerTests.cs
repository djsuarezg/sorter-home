using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SorterHome.Api.Containers;
using SorterHome.Domain.Containers;
using SorterHome.Infrastructure.Database;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Containers;

/// <summary>PUT /api/containers/{id}. The room is 3658 × 3048 mm.</summary>
public sealed class UpdateContainerTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("containers_update"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Saves_the_five_fields_and_returns_the_container_with_its_item_count()
    {
        var container = await SeedContainerAsync(items: 2);
        var client = factory.CreateClient();

        var response = await ContainersApi.PutAsync(
            client,
            container.Id,
            """{"name":"  Shelf ","xMm":1000,"yMm":500,"rotation":90,"stackPosition":2}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new ContainerResponse(container.Id, container.RoomId, ContainersApi.Type, "Shelf", 1000, 500, 90, 2, 2);
        Assert.Equal(expected, await ContainersApi.ReadContainerAsync(response));
        Assert.Equal(expected, await ContainersApi.ReadContainerAsync(await client.GetAsync(ContainersApi.Url(container.Id), Token)));
    }

    [Theory]
    [InlineData("""{"xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""", "name", Container.NameRequired)]
    [InlineData("""{"name":" ","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""", "name", Container.NameRequired)]
    [InlineData("""{"name":"Box","yMm":0,"rotation":0,"stackPosition":0}""", "xMm", Container.XRequired)]
    [InlineData("""{"name":"Box","xMm":0,"rotation":0,"stackPosition":0}""", "yMm", Container.YRequired)]
    [InlineData("""{"name":"Box","xMm":0,"yMm":0,"stackPosition":0}""", "rotation", Container.RotationRequired)]
    [InlineData("""{"name":"Box","xMm":0,"yMm":0,"rotation":0}""", "stackPosition", Container.StackPositionRequired)]
    public async Task Requires_every_field(string json, string field, string message)
    {
        var container = await SeedContainerAsync();

        var response = await ContainersApi.PutAsync(factory.CreateClient(), container.Id, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData(0, 3658 - 775, 3048 - 521, HttpStatusCode.OK)]
    [InlineData(90, 3658 - 521, 3048 - 775, HttpStatusCode.OK)]
    [InlineData(90, 3658 - 521 + 1, 0, HttpStatusCode.BadRequest)]
    [InlineData(90, 0, 3048 - 775 + 1, HttpStatusCode.BadRequest)]
    public async Task Checks_the_walls_with_the_rotation(int rotation, int xMm, int yMm, HttpStatusCode expected)
    {
        var container = await SeedContainerAsync();

        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            $$"""{"name":"Box","xMm":{{xMm}},"yMm":{{yMm}},"rotation":{{rotation}},"stackPosition":0}""");

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Changes_nothing_when_a_rule_is_broken()
    {
        var container = await SeedContainerAsync();

        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            """{"name":"Shelf","xMm":3000,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["xMm"] = [Container.OutsideWidth] }, await RoomsApi.ReadErrorsAsync(response));
        var saved = await ContainersApi.FindSavedAsync(factory.ConnectionString, container.Id);
        Assert.Equal(("Container 1", 0), (saved!.Name, saved.XMm));
    }

    [Fact]
    public async Task Ignores_a_type_in_the_body()
    {
        var container = await SeedContainerAsync();

        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            """{"typeId":"crate","name":"Box","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ContainersApi.Type, (await ContainersApi.ReadContainerAsync(response)).TypeId);
    }

    [Fact]
    public async Task Rejects_a_stored_type_that_is_unknown()
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        container.TypeId = "crate";
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            """{"name":"Box","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["typeId"] = [Container.TypeIdUnknown] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_id()
    {
        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            Guid.CreateVersion7(),
            """{"name":"Box","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_a_container_of_another_household_and_does_not_change_it()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        var container = TestData.Container(theirs);
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);

        var response = await ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            """{"name":"Mine now","xMm":10,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var saved = await ContainersApi.FindSavedAsync(factory.ConnectionString, container.Id);
        Assert.Equal(("Container 1", 0), (saved!.Name, saved.XMm));
    }

    [Fact]
    public async Task Answers_404_when_the_container_is_deleted_between_the_read_and_the_save()
    {
        var container = await SeedContainerAsync();
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<SorterHomeDbContext>(options =>
                    options.AddInterceptors(new DeleteContainerBeforeSaving(factory.ConnectionString, container.Id)))))
            .CreateClient();

        var response = await ContainersApi.PutAsync(
            client,
            container.Id,
            """{"name":"Shelf","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(await ContainersApi.FindSavedAsync(factory.ConnectionString, container.Id));
    }

    [Fact]
    public async Task Waits_for_the_room_lock_and_then_checks_the_new_size()
    {
        var container = await SeedContainerAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, container.RoomId);

        var request = ContainersApi.PutAsync(
            factory.CreateClient(),
            container.Id,
            $$"""{"name":"Box","xMm":{{3658 - 775}},"yMm":0,"rotation":0,"stackPosition":0}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        await held.ExecuteAsync($"UPDATE rooms SET width_mm = 3000 WHERE id = '{container.RoomId}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["xMm"] = [Container.OutsideWidth] }, await RoomsApi.ReadErrorsAsync(response));
    }

    private async Task<Container> SeedContainerAsync(int items = 0)
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        for (var position = 0; position < items; position++)
        {
            TestData.Item(container, position);
        }

        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return container;
    }

    /// <summary>
    /// Deletes the container from another connection just before EF saves the change: the same as a
    /// DELETE that arrives while a PUT is between its read and its save. Deleting a container does
    /// not need the room lock, so it does not wait for the PUT.
    /// </summary>
    internal sealed class DeleteContainerBeforeSaving(string connectionString, Guid containerId) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("DELETE FROM containers WHERE id = @id", connection);
            command.Parameters.AddWithValue("id", containerId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }
}
