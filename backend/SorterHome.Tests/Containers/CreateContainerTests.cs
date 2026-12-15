using System.Net;
using System.Text;
using SorterHome.Api.Containers;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Rooms;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Containers;

/// <summary>
/// POST /api/rooms/{roomId}/containers. The room is 3658 × 3048 mm and a Tough Box is
/// 775 × 521 mm (521 × 775 rotated).
/// </summary>
public sealed class CreateContainerTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("containers_create"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Creates_a_container_with_a_location_that_leads_to_it()
    {
        var room = await SeedRoomAsync();
        var client = factory.CreateClient();

        var response = await ContainersApi.PostAsync(
            client,
            room.Id,
            """{"typeId":"tough-box-27-gal","name":"Tools","xMm":100,"yMm":200,"rotation":90,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var container = await ContainersApi.ReadContainerAsync(response);
        Assert.Equal(new ContainerResponse(container.Id, room.Id, ContainersApi.Type, "Tools", 100, 200, 90, 0, 0), container);
        Assert.Equal(7, container.Id.Version);
        Assert.Equal($"http://localhost/api/containers/{container.Id}", response.Headers.Location?.ToString());
        var saved = await client.GetAsync(response.Headers.Location, Token);
        Assert.Equal(container, await ContainersApi.ReadContainerAsync(saved));
    }

    [Fact]
    public async Task Gives_the_automatic_name_with_gaps_and_ignoring_case()
    {
        var room = TestData.Room();
        TestData.Container(room).Name = "container 1";
        var third = TestData.Container(room);
        third.Name = "CONTAINER 3";
        third.XMm = 1000;
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var client = factory.CreateClient();

        var first = await ContainersApi.PostAsync(client, room.Id, ContainersApi.NewContainer(xMm: 2000));
        var second = await ContainersApi.PostAsync(client, room.Id, """{"typeId":"tough-box-27-gal","name":null,"xMm":0,"yMm":1000,"rotation":0,"stackPosition":0}""");

        Assert.Equal("Container 2", (await ContainersApi.ReadContainerAsync(first)).Name);
        Assert.Equal("Container 4", (await ContainersApi.ReadContainerAsync(second)).Name);
    }

    [Fact]
    public async Task Counts_only_the_names_of_its_own_room()
    {
        var other = TestData.Room();
        TestData.Container(other);
        var room = TestData.Room();
        await RoomsApi.SeedAsync(factory.ConnectionString, other, room);

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer());

        Assert.Equal("Container 1", (await ContainersApi.ReadContainerAsync(response)).Name);
    }

    [Fact]
    public async Task Trims_the_name_and_keeps_accents()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(
            factory.CreateClient(),
            room.Id,
            """{"typeId":"tough-box-27-gal","name":"  Jardín  ","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal("Jardín", (await ContainersApi.ReadContainerAsync(response)).Name);
    }

    [Theory]
    [InlineData("\"\"", Container.NameRequired)]
    [InlineData("\"   \"", Container.NameRequired)]
    [InlineData("\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", Container.NameTooLong)]
    public async Task Rejects_a_name_that_comes_and_is_not_valid(string name, string message)
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"typeId":"tough-box-27-gal","name":{{name}},"xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["name"] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("""{"xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""", Container.TypeIdRequired)]
    [InlineData("""{"typeId":"crate","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""", Container.TypeIdUnknown)]
    [InlineData("""{"typeId":"Tough-Box-27-Gal","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""", Container.TypeIdUnknown)]
    public async Task Requires_a_known_type(string json, string message)
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["typeId"] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Requires_every_field_but_the_name_and_returns_every_error_in_the_standard_shape()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, "{}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["typeId"] = [Container.TypeIdRequired],
                ["xMm"] = [Container.XRequired],
                ["yMm"] = [Container.YRequired],
                ["rotation"] = [Container.RotationRequired],
                ["stackPosition"] = [Container.StackPositionRequired],
            },
            await RoomsApi.ReadErrorsAsync(response));
        Assert.Equal(0, await CountContainersAsync(room.Id));
    }

    [Fact]
    public async Task Rejects_negative_values_and_another_rotation()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer(-1, -1, 180, -1));

        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["xMm"] = [Container.XNegative],
                ["yMm"] = [Container.YNegative],
                ["rotation"] = [Container.RotationInvalid],
                ["stackPosition"] = [Container.StackPositionNegative],
            },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData(0, 3658 - 775, 3048 - 521)]
    [InlineData(90, 3658 - 521, 3048 - 775)]
    public async Task Accepts_a_container_that_touches_the_walls(int rotation, int xMm, int yMm)
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer(xMm, yMm, rotation));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(0, 3658 - 775 + 1, 0, "xMm", Container.OutsideWidth)]
    [InlineData(90, 3658 - 521 + 1, 0, "xMm", Container.OutsideWidth)]
    [InlineData(0, 0, 3048 - 521 + 1, "yMm", Container.OutsideDepth)]
    [InlineData(90, 0, 3048 - 775 + 1, "yMm", Container.OutsideDepth)]
    public async Task Rejects_a_container_1_mm_outside_a_wall(int rotation, int xMm, int yMm, string field, string message)
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer(xMm, yMm, rotation));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
        Assert.Equal(0, await CountContainersAsync(room.Id));
    }

    [Fact]
    public async Task Rejects_the_largest_position_without_overflowing()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.NewContainer(int.MaxValue, int.MaxValue, 0, int.MaxValue));

        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["xMm"] = [Container.OutsideWidth],
                ["yMm"] = [Container.OutsideDepth],
            },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("10.5")]
    [InlineData("\"10\"")]
    [InlineData("true")]
    public async Task Rejects_an_x_that_is_not_a_whole_json_number_of_the_int_range(string x)
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"typeId":"tough-box-27-gal","xMm":{{x}},"yMm":0,"rotation":0,"stackPosition":0}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await RoomsApi.ReadErrorsAsync(response);
        Assert.Equal(["$.xMm"], errors.Keys);
        Assert.DoesNotContain("System.", errors["$.xMm"].Single());
    }

    [Fact]
    public async Task Rejects_an_empty_json_body()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, "");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { [""] = ["A non-empty request body is required."] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Rejects_an_empty_body_without_a_content_type()
    {
        var room = await SeedRoomAsync();
        var content = new ByteArrayContent([]);

        var response = await factory.CreateClient().PostAsync(ContainersApi.RoomUrl(room.Id), content, Token);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_json_that_cannot_be_read()
    {
        var room = await SeedRoomAsync();

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, """{"typeId":""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith("$", Assert.Single((await RoomsApi.ReadErrorsAsync(response)).Keys));
    }

    [Fact]
    public async Task Rejects_a_body_that_is_not_json()
    {
        var room = await SeedRoomAsync();
        var content = new StringContent("Tools", Encoding.UTF8, "text/plain");

        var response = await factory.CreateClient().PostAsync(ContainersApi.RoomUrl(room.Id), content, Token);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Ignores_unknown_fields_and_never_takes_the_room_or_the_id_from_the_body()
    {
        var room = await SeedRoomAsync();
        var other = await SeedRoomAsync();
        var id = Guid.CreateVersion7();
        var json = $$"""{"typeId":"tough-box-27-gal","id":"{{id}}","roomId":"{{other.Id}}","itemCount":7,"color":"red","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""";

        var response = await ContainersApi.PostAsync(factory.CreateClient(), room.Id, json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var container = await ContainersApi.ReadContainerAsync(response);
        Assert.Equal((room.Id, 0), (container.RoomId, container.ItemCount));
        Assert.NotEqual(id, container.Id);
        Assert.Equal(room.Id, (await ContainersApi.FindSavedAsync(factory.ConnectionString, container.Id))!.RoomId);
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_room()
    {
        var response = await ContainersApi.PostAsync(factory.CreateClient(), Guid.CreateVersion7(), ContainersApi.NewContainer());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_a_room_of_another_household_and_adds_nothing()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);

        var response = await ContainersApi.PostAsync(factory.CreateClient(), theirs.Id, ContainersApi.NewContainer());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountContainersAsync(theirs.Id));
    }

    [Fact]
    public async Task Waits_for_the_room_lock_and_then_checks_the_new_size()
    {
        var room = await SeedRoomAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, room.Id);

        // Touches the right wall of the room as it is now (3658 mm wide).
        var request = ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer(xMm: 3658 - 775));
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        // The other transaction shrinks the room before it releases the lock.
        await held.ExecuteAsync($"UPDATE rooms SET width_mm = 3000 WHERE id = '{room.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["xMm"] = [Container.OutsideWidth] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Answers_404_when_the_room_is_deleted_while_it_waits_for_the_lock()
    {
        var room = await SeedRoomAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, room.Id);

        var request = ContainersApi.PostAsync(factory.CreateClient(), room.Id, ContainersApi.NewContainer());
        await held.WaitUntilSomeoneWaitsAsync(request);
        await held.ExecuteAsync($"DELETE FROM rooms WHERE id = '{room.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await CountContainersAsync(room.Id));
    }

    private async Task<Room> SeedRoomAsync()
    {
        var room = TestData.Room();
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return room;
    }

    private Task<int> CountContainersAsync(Guid roomId) =>
        ContainersApi.CountAsync(
            factory.ConnectionString,
            $"SELECT count(*)::int AS \"Value\" FROM containers WHERE room_id = {roomId}");
}
