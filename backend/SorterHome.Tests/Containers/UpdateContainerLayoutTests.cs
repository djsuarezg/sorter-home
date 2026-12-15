using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SorterHome.Api.Containers;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Rooms;
using SorterHome.Infrastructure.Database;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Containers;

/// <summary>PUT /api/rooms/{roomId}/containers/layout: all the containers of the list, or none.</summary>
public sealed class UpdateContainerLayoutTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("containers_layout"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Moves_and_rotates_a_stack_and_answers_the_sent_containers_in_creation_order()
    {
        var (room, bottom, top, alone) = await SeedStackAsync();

        // Sent top first: the answer follows the ids, not the order of the list.
        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(
                ContainersApi.Entry(top.Id, 1000, 1500, 90, 1),
                ContainersApi.Entry(bottom.Id, 1000, 1500, 90, 0)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [
                new ContainerResponse(bottom.Id, room.Id, ContainersApi.Type, "Bottom", 1000, 1500, 90, 0, 1),
                new ContainerResponse(top.Id, room.Id, ContainersApi.Type, "Top", 1000, 1500, 90, 1, 0),
            ],
            await ContainersApi.ReadContainersAsync(response));
        var untouched = await ContainersApi.FindSavedAsync(factory.ConnectionString, alone.Id);
        Assert.Equal((2000, 0), (untouched!.XMm, untouched.YMm));
    }

    [Fact]
    public async Task Reorders_a_stack()
    {
        var (room, bottom, top, _) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(ContainersApi.Entry(bottom.Id, 0, 0, 0, 1), ContainersApi.Entry(top.Id, 0, 0, 0, 0)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await ContainersApi.FindSavedAsync(factory.ConnectionString, bottom.Id))!.StackPosition);
        Assert.Equal(0, (await ContainersApi.FindSavedAsync(factory.ConnectionString, top.Id))!.StackPosition);
    }

    [Fact]
    public async Task Takes_one_container_out_of_its_stack()
    {
        var (room, _, top, _) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(ContainersApi.Entry(top.Id, 0, 1000, 0, 0)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var moved = Assert.Single(await ContainersApi.ReadContainersAsync(response));
        Assert.Equal((0, 1000, 0), (moved.XMm, moved.YMm, moved.StackPosition));
    }

    [Fact]
    public async Task Requires_the_list()
    {
        var (room, _, _, _) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(factory.CreateClient(), room.Id, "{}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["containers"] = [ContainerLayout.ContainersRequired] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Rejects_an_empty_list()
    {
        var (room, _, _, _) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(factory.CreateClient(), room.Id, """{"containers":[]}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["containers"] = [ContainerLayout.ContainersEmpty] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Reports_every_problem_with_the_index_of_its_entry_and_saves_nothing()
    {
        var (room, bottom, top, alone) = await SeedStackAsync();
        var other = TestData.Room();
        var theirs = TestData.Container(other);
        var otherHousehold = TestData.Room(Guid.CreateVersion7());
        var foreign = TestData.Container(otherHousehold);
        await RoomsApi.SeedAsync(factory.ConnectionString, other, otherHousehold);

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(
                ContainersApi.Entry(bottom.Id, 1000, 1000, 0, 0),
                "null",
                """{"xMm":0,"yMm":0,"rotation":0,"stackPosition":0}""",
                ContainersApi.Entry(bottom.Id, 0, 0, 0, 0),
                ContainersApi.Entry(theirs.Id, 0, 0, 0, 0),
                ContainersApi.Entry(foreign.Id, 0, 0, 0, 0),
                ContainersApi.Entry(Guid.CreateVersion7(), 0, 0, 0, 0),
                ContainersApi.Entry(top.Id, 3000, 0, 45, -1),
                $$"""{"id":"{{alone.Id}}","xMm":3000,"rotation":0,"stackPosition":0}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["containers[1]"] = [ContainerLayout.EntryRequired],
                ["containers[2].id"] = [ContainerLayout.IdRequired],
                ["containers[3].id"] = [ContainerLayout.IdRepeated],
                ["containers[4].id"] = [ContainerLayout.NotInRoom],
                ["containers[5].id"] = [ContainerLayout.NotInRoom],
                ["containers[6].id"] = [ContainerLayout.NotInRoom],
                ["containers[7].rotation"] = [Container.RotationInvalid],
                ["containers[7].stackPosition"] = [Container.StackPositionNegative],
                ["containers[8].xMm"] = [Container.OutsideWidth],
                ["containers[8].yMm"] = [Container.YRequired],
            },
            await RoomsApi.ReadErrorsAsync(response));
        // The first entry was valid, but nothing was saved.
        Assert.Equal(0, (await ContainersApi.FindSavedAsync(factory.ConnectionString, bottom.Id))!.XMm);
        Assert.Equal(0, (await ContainersApi.FindSavedAsync(factory.ConnectionString, theirs.Id))!.XMm);
    }

    [Theory]
    [InlineData(0, 3658 - 775, 3048 - 521, HttpStatusCode.OK)]
    [InlineData(90, 3658 - 521, 3048 - 775, HttpStatusCode.OK)]
    [InlineData(0, 3658 - 775 + 1, 0, HttpStatusCode.BadRequest)]
    [InlineData(90, 0, 3048 - 775 + 1, HttpStatusCode.BadRequest)]
    public async Task Checks_the_walls_with_the_rotation(int rotation, int xMm, int yMm, HttpStatusCode expected)
    {
        var (room, _, _, alone) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(ContainersApi.Entry(alone.Id, xMm, yMm, rotation, 0)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_a_value_that_cannot_be_read_with_its_json_path()
    {
        var (room, bottom, _, _) = await SeedStackAsync();

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            $$"""{"containers":[{{ContainersApi.Entry(bottom.Id, 0, 0, 0, 0)}},{"id":"box","xMm":0,"yMm":0,"rotation":0,"stackPosition":0}]}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["$.containers[1].id"], (await RoomsApi.ReadErrorsAsync(response)).Keys);
    }

    [Fact]
    public async Task Answers_404_for_an_unknown_room()
    {
        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            Guid.CreateVersion7(),
            ContainersApi.Layout(ContainersApi.Entry(Guid.CreateVersion7(), 0, 0, 0, 0)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Answers_404_for_a_room_of_another_household_and_changes_nothing()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        var container = TestData.Container(theirs);
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);

        var response = await ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            theirs.Id,
            ContainersApi.Layout(ContainersApi.Entry(container.Id, 100, 0, 0, 0)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, (await ContainersApi.FindSavedAsync(factory.ConnectionString, container.Id))!.XMm);
    }

    [Fact]
    public async Task Answers_404_and_saves_nothing_when_a_container_is_deleted_between_the_read_and_the_save()
    {
        var (room, bottom, top, _) = await SeedStackAsync();
        var client = factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<SorterHomeDbContext>(options =>
                    options.AddInterceptors(new UpdateContainerTests.DeleteContainerBeforeSaving(factory.ConnectionString, top.Id)))))
            .CreateClient();

        var response = await ContainersApi.PutLayoutAsync(
            client,
            room.Id,
            ContainersApi.Layout(ContainersApi.Entry(bottom.Id, 1000, 1000, 0, 0), ContainersApi.Entry(top.Id, 1000, 1000, 0, 1)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(await ContainersApi.FindSavedAsync(factory.ConnectionString, top.Id));
        Assert.Equal(0, (await ContainersApi.FindSavedAsync(factory.ConnectionString, bottom.Id))!.XMm);
    }

    [Fact]
    public async Task Waits_for_the_room_lock_and_then_checks_the_new_size()
    {
        var (room, _, _, alone) = await SeedStackAsync();
        await using var held = await HeldRowLock.TakeRoomAsync(factory.ConnectionString, room.Id);

        var request = ContainersApi.PutLayoutAsync(
            factory.CreateClient(),
            room.Id,
            ContainersApi.Layout(ContainersApi.Entry(alone.Id, 3658 - 775, 0, 0, 0)));
        await held.WaitUntilSomeoneWaitsAsync(request);
        Assert.False(request.IsCompleted);
        await held.ExecuteAsync($"UPDATE rooms SET width_mm = 3000 WHERE id = '{room.Id}'");
        await held.ReleaseAsync();
        var response = await request.WaitAsync(HeldRowLock.Timeout, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            new Dictionary<string, string[]> { ["containers[0].xMm"] = [Container.OutsideWidth] },
            await RoomsApi.ReadErrorsAsync(response));
    }

    /// <summary>A room with a stack of two at 0,0 (the bottom one has an item) and one alone at 2000,0.</summary>
    private async Task<(Room Room, Container Bottom, Container Top, Container Alone)> SeedStackAsync()
    {
        var room = TestData.Room();
        var createdAt = DateTimeOffset.UtcNow;
        var bottom = NewContainer(room, Guid.CreateVersion7(createdAt), "Bottom", 0, 0);
        var top = NewContainer(room, Guid.CreateVersion7(createdAt.AddMilliseconds(1)), "Top", 0, 1);
        var alone = NewContainer(room, Guid.CreateVersion7(createdAt.AddMilliseconds(2)), "Alone", 2000, 0);
        TestData.Item(bottom);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return (room, bottom, top, alone);
    }

    private static Container NewContainer(Room room, Guid id, string name, int xMm, int stackPosition)
    {
        var container = new Container
        {
            Id = id,
            TypeId = ContainersApi.Type,
            Name = name,
            XMm = xMm,
            YMm = 0,
            Rotation = 0,
            StackPosition = stackPosition,
        };
        room.Containers.Add(container);
        return container;
    }
}
