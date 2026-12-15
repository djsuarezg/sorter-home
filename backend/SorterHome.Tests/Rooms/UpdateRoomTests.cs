using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SorterHome.Api.Rooms;
using SorterHome.Domain.Rooms;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;

namespace SorterHome.Tests.Rooms;

/// <summary>PUT /api/rooms/{id}.</summary>
public sealed class UpdateRoomTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("rooms_update"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Saves_the_three_fields_and_returns_the_room_with_its_counts()
    {
        var room = TestData.Room();
        TestData.Item(TestData.Container(room));
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var client = factory.CreateClient();

        var response = await RoomsApi.PutAsync(client, room.Id, """{"name":"Shed","widthMm":6096,"depthMm":1524}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var expected = new RoomResponse(room.Id, "Shed", 6096, 1524, 1, 1);
        Assert.Equal(expected, await RoomsApi.ReadRoomAsync(response));
        Assert.Equal(expected, await RoomsApi.ReadRoomAsync(await client.GetAsync($"{RoomsApi.Url}/{room.Id}", Token)));
    }

    [Fact]
    public async Task Trims_the_name()
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":"  Shed ","widthMm":3658,"depthMm":3048}""");

        Assert.Equal("Shed", (await RoomsApi.ReadRoomAsync(response)).Name);
    }

    [Theory]
    [InlineData(1219, 30480)]
    [InlineData(30480, 1219)]
    public async Task Accepts_the_limits(int widthMm, int depthMm)
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"name":"Garage","widthMm":{{widthMm}},"depthMm":{{depthMm}}}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await RoomsApi.ReadRoomAsync(response);
        Assert.Equal((widthMm, depthMm), (saved.WidthMm, saved.DepthMm));
    }

    [Theory]
    [InlineData(1218, 3048, "widthMm", Room.WidthOutOfRange)]
    [InlineData(30481, 3048, "widthMm", Room.WidthOutOfRange)]
    [InlineData(3658, 1218, "depthMm", Room.DepthOutOfRange)]
    [InlineData(3658, 30481, "depthMm", Room.DepthOutOfRange)]
    public async Task Rejects_a_size_out_of_range(int widthMm, int depthMm, string field, string message)
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"name":"Garage","widthMm":{{widthMm}},"depthMm":{{depthMm}}}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("""{"widthMm":3658,"depthMm":3048}""", "name", Room.NameRequired)]
    [InlineData("""{"name":"Garage","depthMm":3048}""", "widthMm", Room.WidthRequired)]
    [InlineData("""{"name":"Garage","widthMm":3658}""", "depthMm", Room.DepthRequired)]
    public async Task Requires_every_field(string json, string field, string message)
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(factory.CreateClient(), room.Id, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("1219.5")]
    [InlineData("\"abc\"")]
    [InlineData("\"3658\"")]
    [InlineData("true")]
    public async Task Rejects_a_width_that_is_not_a_whole_json_number(string width)
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"name":"Garage","widthMm":{{width}},"depthMm":3048}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await RoomsApi.ReadErrorsAsync(response);
        Assert.Equal(["$.widthMm"], errors.Keys);
        // A short stable message, without the internal type names of .NET.
        Assert.DoesNotContain("System.", errors["$.widthMm"].Single());
    }

    [Fact]
    public async Task Returns_every_error_in_the_standard_shape()
    {
        var room = await SeedRoomAsync();

        var response = await RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":" ","widthMm":1218}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        var root = body.RootElement;
        Assert.Equal("https://tools.ietf.org/html/rfc9110#section-15.5.1", root.GetProperty("type").GetString());
        Assert.Equal("One or more validation errors occurred.", root.GetProperty("title").GetString());
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("traceId").GetString()));
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["name"] = [Room.NameRequired],
                ["widthMm"] = [Room.WidthOutOfRange],
                ["depthMm"] = [Room.DepthRequired],
            },
            await RoomsApi.ReadErrorsAsync(response));
        // Nothing was saved.
        var saved = await RoomsApi.ReadRoomAsync(await factory.CreateClient().GetAsync($"{RoomsApi.Url}/{room.Id}", Token));
        Assert.Equal(("Garage", 3658), (saved.Name, saved.WidthMm));
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_id()
    {
        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            Guid.CreateVersion7(),
            """{"name":"Garage","widthMm":3658,"depthMm":3048}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_a_room_of_another_household_and_does_not_change_it()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            theirs.Id,
            """{"name":"Mine now","widthMm":6096,"depthMm":6096}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using var database = TestDatabase.Open(factory.ConnectionString, theirs.HouseholdId);
        var saved = await database.Context.Rooms.SingleAsync(room => room.Id == theirs.Id, Token);
        Assert.Equal(("Garage", 3658), (saved.Name, saved.WidthMm));
    }

    /// <summary>
    /// Since step 5.4a the PUT locks the room row first, so a DELETE can no longer slip in between
    /// its read and its save: it waits. The DELETE that arrives first wins and the PUT answers 404.
    /// </summary>
    [Fact]
    public async Task Answers_404_when_the_room_is_deleted_while_it_waits_for_the_lock()
    {
        var room = await SeedRoomAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, room.Id);

        var request = RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":"Shed","widthMm":3658,"depthMm":3048}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        await held.ExecuteAsync($"DELETE FROM rooms WHERE id = '{room.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(await RoomsApi.ExistsAsync(factory.ConnectionString, room.Id));
    }

    [Fact]
    public async Task Waits_for_the_room_lock_and_then_checks_the_containers_added_meanwhile()
    {
        var room = await SeedRoomAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, room.Id);

        var request = RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":"Garage","widthMm":1219,"depthMm":3048}""");
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        // Another request adds a container near the right wall before it releases the lock.
        await held.ExecuteAsync(
            $"INSERT INTO containers (id, room_id, type_id, name, x_mm, y_mm, rotation, stack_position) "
            + $"VALUES ('{Guid.CreateVersion7()}', '{room.Id}', 'tough-box-27-gal', 'Container 1', 2000, 0, 0, 0)");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["widthMm"] = [Room.WidthTooSmallForContainers] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    // A Tough Box is 775 × 521 mm; rotated 90 it is 521 × 775.
    [Theory]
    [InlineData(0, 2000 + 775, 1000 + 521)]
    [InlineData(90, 2000 + 521, 1000 + 775)]
    public async Task Accepts_a_size_that_touches_the_containers(int rotation, int widthMm, int depthMm)
    {
        var room = await SeedRoomWithContainerAsync(2000, 1000, rotation);

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"name":"Garage","widthMm":{{widthMm}},"depthMm":{{depthMm}}}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await RoomsApi.ReadRoomAsync(response);
        Assert.Equal((widthMm, depthMm), (saved.WidthMm, saved.DepthMm));
    }

    [Theory]
    [InlineData(0, 2000 + 775 - 1, 3048, "widthMm", Room.WidthTooSmallForContainers)]
    [InlineData(90, 2000 + 521 - 1, 3048, "widthMm", Room.WidthTooSmallForContainers)]
    [InlineData(0, 3658, 1000 + 521 - 1, "depthMm", Room.DepthTooSmallForContainers)]
    [InlineData(90, 3658, 1000 + 775 - 1, "depthMm", Room.DepthTooSmallForContainers)]
    public async Task Rejects_a_size_smaller_than_a_container_and_changes_nothing(
        int rotation,
        int widthMm,
        int depthMm,
        string field,
        string message)
    {
        var room = await SeedRoomWithContainerAsync(2000, 1000, rotation);

        var response = await RoomsApi.PutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"name":"Shed","widthMm":{{widthMm}},"depthMm":{{depthMm}}}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
        var saved = await RoomsApi.ReadRoomAsync(await factory.CreateClient().GetAsync($"{RoomsApi.Url}/{room.Id}", Token));
        Assert.Equal(("Garage", 3658, 3048), (saved.Name, saved.WidthMm, saved.DepthMm));
    }

    [Fact]
    public async Task Reports_the_width_and_the_depth_together()
    {
        var room = await SeedRoomWithContainerAsync(2000, 1000, 0);

        var response = await RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":"Garage","widthMm":1219,"depthMm":1219}""");

        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["widthMm"] = [Room.WidthTooSmallForContainers],
                ["depthMm"] = [Room.DepthTooSmallForContainers],
            },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Counts_only_the_containers_of_this_room()
    {
        var room = await SeedRoomAsync();
        var other = TestData.Room();
        TestData.Container(other).XMm = 2800;
        await RoomsApi.SeedAsync(factory.ConnectionString, other);

        var response = await RoomsApi.PutAsync(factory.CreateClient(), room.Id, """{"name":"Garage","widthMm":1219,"depthMm":1219}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<Room> SeedRoomWithContainerAsync(int xMm, int yMm, int rotation)
    {
        var room = TestData.Room();
        var container = TestData.Container(room);
        container.XMm = xMm;
        container.YMm = yMm;
        container.Rotation = rotation;
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return room;
    }

    private async Task<Room> SeedRoomAsync()
    {
        var room = TestData.Room();
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return room;
    }
}
