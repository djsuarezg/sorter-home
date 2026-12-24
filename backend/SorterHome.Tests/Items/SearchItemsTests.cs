using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using SorterHome.Api.Items;
using SorterHome.Domain.Items;
using SorterHome.Domain.Rooms;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>
/// GET /api/items: the search of FR-11. The cases follow the frontend's item-search.spec.ts. Each
/// test has its own household, so the results are exactly its items.
/// </summary>
public sealed class SearchItemsTests(PostgresServer server) : IAsyncLifetime
{
    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_search"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Finds_a_word_in_the_name_or_in_the_description()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Cable USB");
            SearchApi.Add(c, "Charger", description: "with a cable");
            SearchApi.Add(c, "Hammer");
        });

        Assert.Equal(["Cable USB", "Charger"], await SearchApi.NamesAsync(client, "q=cable"));
    }

    [Fact]
    public async Task Ignores_case_accents_and_repeated_spaces_in_the_text_and_in_the_items()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Cámara");
            SearchApi.Add(c, "camara 2");
            SearchApi.Add(c, "Lens", description: "Black\n\n  camera   bag");
        });

        Assert.Equal(["Cámara", "camara 2"], await SearchApi.NamesAsync(client, "q=CAMARA"));
        Assert.Equal(["Cámara", "camara 2"], await SearchApi.NamesAsync(client, "q=c%C3%A1mara"));
        Assert.Equal(["Lens"], await SearchApi.NamesAsync(client, "q=camera%20%20bag"));
    }

    [Fact]
    public async Task Matches_a_word_anywhere_in_the_text()
    {
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Cable"));

        Assert.Equal(["Cable"], await SearchApi.NamesAsync(client, "q=abl"));
    }

    [Fact]
    public async Task Needs_every_word_in_any_order_each_in_the_name_or_the_description()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "USB cable", description: "black");
            SearchApi.Add(c, "USB hub");
            SearchApi.Add(c, "Black box");
        });

        Assert.Equal(["USB cable"], await SearchApi.NamesAsync(client, "q=black+usb"));
        Assert.Equal(["USB cable"], await SearchApi.NamesAsync(client, "q=cable+usb"));
    }

    [Fact]
    public async Task Does_not_look_in_the_category()
    {
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Rake", category: "Garden"));

        Assert.Empty(await SearchApi.NamesAsync(client, "q=garden"));
    }

    [Fact]
    public async Task Does_not_take_percent_underscore_or_backslash_as_wildcards()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "50% off");
            SearchApi.Add(c, "500 screws");
            SearchApi.Add(c, "a_b");
            SearchApi.Add(c, "axb");
            SearchApi.Add(c, "c:\\temp");
            SearchApi.Add(c, "ctemp");
        });

        Assert.Equal(["50% off"], await SearchApi.NamesAsync(client, "q=50%25"));
        Assert.Equal(["a_b"], await SearchApi.NamesAsync(client, "q=a_b"));
        Assert.Equal(["c:\\temp"], await SearchApi.NamesAsync(client, "q=%5C"));
    }

    [Fact]
    public async Task Searches_every_room_and_every_container()
    {
        var household = Guid.CreateVersion7();
        var garage = TestData.Room(household);
        SearchApi.Add(TestData.Container(garage), "Cable A");
        var second = TestData.Container(garage);
        second.XMm = 1000;
        SearchApi.Add(second, "Cable B");
        var attic = TestData.Room(household);
        SearchApi.Add(TestData.Container(attic), "Cable C");
        await RoomsApi.SeedAsync(factory.ConnectionString, garage, attic);

        var names = await SearchApi.NamesAsync(factory.ForHousehold(household).CreateClient(), "q=cable");

        Assert.Equal(["Cable A", "Cable B", "Cable C"], names);
    }

    [Theory]
    [InlineData("")]
    [InlineData("q=")]
    [InlineData("q=%20%20")]
    [InlineData("category=%20")]
    [InlineData("nocategory=false&out=false&todo=false")]
    public async Task An_empty_search_lists_nothing(string query)
    {
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Nails"));

        var response = await SearchApi.SearchAsync(client, query);

        Assert.Equal(0, response.Total);
        Assert.Empty(response.Results);
    }

    [Fact]
    public async Task A_filter_alone_lists_its_items()
    {
        var (client, _, room) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Nails");
            SearchApi.Add(c, "Hammer");
        });

        Assert.Equal(["Hammer", "Nails"], await SearchApi.NamesAsync(client, $"room={room.Id}"));
    }

    [Fact]
    public async Task Keeps_the_items_of_a_category_compared_like_categories_are()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Rake", category: "Jardín");
            SearchApi.Add(c, "Hose", category: "jardin");
            SearchApi.Add(c, "Nails", category: "Tools");
            SearchApi.Add(c, "Glue");
        });

        Assert.Equal(["Hose", "Rake"], await SearchApi.NamesAsync(client, "category=%20JARDIN%20"));
    }

    [Fact]
    public async Task A_category_that_no_item_uses_gives_no_results()
    {
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Rake", category: "Garden"));

        var response = await SearchApi.SearchAsync(client, "category=Kitchen");

        Assert.Equal(0, response.Total);
    }

    [Fact]
    public async Task No_category_keeps_the_items_without_a_category_also_a_category_of_marks_only()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Rake", category: "Garden");
            SearchApi.Add(c, "Glue");
            SearchApi.Add(c, "Tape", category: CodePoints.Parse("0301"));
        });

        Assert.Equal(["Glue", "Tape"], await SearchApi.NamesAsync(client, "nocategory=true"));
    }

    [Fact]
    public async Task No_category_wins_when_a_category_is_given_with_it()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Rake", category: "Garden");
            SearchApi.Add(c, "Glue");
        });

        Assert.Equal(["Glue"], await SearchApi.NamesAsync(client, "category=Garden&nocategory=true"));
    }

    [Fact]
    public async Task Keeps_the_items_of_a_room()
    {
        var household = Guid.CreateVersion7();
        var garage = TestData.Room(household);
        SearchApi.Add(TestData.Container(garage), "Cable A");
        var attic = TestData.Room(household);
        SearchApi.Add(TestData.Container(attic), "Cable B");
        await RoomsApi.SeedAsync(factory.ConnectionString, garage, attic);

        var names = await SearchApi.NamesAsync(factory.ForHousehold(household).CreateClient(), $"q=cable&room={attic.Id}");

        Assert.Equal(["Cable B"], names);
    }

    [Fact]
    public async Task A_room_that_does_not_exist_or_belongs_to_another_household_gives_no_results()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        SearchApi.Add(TestData.Container(theirs), "Cable");
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Cable"));

        Assert.Equal(0, (await SearchApi.SearchAsync(client, $"room={theirs.Id}")).Total);
        Assert.Equal(0, (await SearchApi.SearchAsync(client, $"room={Guid.CreateVersion7()}")).Total);
    }

    [Fact]
    public async Task Out_of_the_container_keeps_the_items_with_units_out()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Nails", quantityOut: 20);
            SearchApi.Add(c, "Hammer");
        });

        Assert.Equal(["Nails"], await SearchApi.NamesAsync(client, "out=true"));
    }

    [Fact]
    public async Task To_complete_keeps_the_items_with_an_automatic_name()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Item 2");
            SearchApi.Add(c, "item 10");
            SearchApi.Add(c, "Item 03");
            SearchApi.Add(c, "My Item 4");
            SearchApi.Add(c, "Hammer");
        });

        Assert.Equal(["Item 2", "item 10"], await SearchApi.NamesAsync(client, "todo=true"));
    }

    [Fact]
    public async Task Combines_the_text_and_every_filter_that_is_set()
    {
        var (client, _, room) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Item 1", description: "cable", category: "Tools", quantityOut: 1);
            SearchApi.Add(c, "Item 2", description: "cable", category: "Tools");
            SearchApi.Add(c, "Item 3", description: "cable", category: "Garden", quantityOut: 1);
            SearchApi.Add(c, "Cable", category: "Tools", quantityOut: 1);
        });

        var names = await SearchApi.NamesAsync(client, $"q=cable&category=tools&room={room.Id}&out=true&todo=true");

        Assert.Equal(["Item 1"], names);
    }

    [Fact]
    public async Task Puts_first_the_items_that_match_in_the_name()
    {
        var (client, _, _) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Adapter", description: "usb cable");
            SearchApi.Add(c, "USB cable");
            SearchApi.Add(c, "Box", description: "usb");
            SearchApi.Add(c, "USB hub", description: "cable");
        });

        Assert.Equal(["USB cable", "Adapter", "USB hub"], await SearchApi.NamesAsync(client, "q=usb+cable"));
        Assert.Equal(["USB cable", "USB hub", "Adapter", "Box"], await SearchApi.NamesAsync(client, "q=usb"));
    }

    [Fact]
    public async Task Orders_by_name_in_natural_order_ignoring_case()
    {
        var (client, _, room) = await SeedAsync(c =>
        {
            SearchApi.Add(c, "Item 10");
            SearchApi.Add(c, "item 2");
            SearchApi.Add(c, "Item 1");
            SearchApi.Add(c, "hammer");
        });

        Assert.Equal(["hammer", "Item 1", "item 2", "Item 10"], await SearchApi.NamesAsync(client, $"room={room.Id}"));
    }

    [Fact]
    public async Task Keeps_the_order_of_the_rooms_and_the_stored_order_for_the_same_name()
    {
        var household = Guid.CreateVersion7();
        var createdAt = DateTimeOffset.UtcNow;
        var first = new Room { Id = Guid.CreateVersion7(createdAt), HouseholdId = household, Name = "Garage", WidthMm = 3658, DepthMm = 3048 };
        var second = new Room { Id = Guid.CreateVersion7(createdAt.AddMilliseconds(1)), HouseholdId = household, Name = "Attic", WidthMm = 3658, DepthMm = 3048 };
        var a = SearchApi.Add(TestData.Container(second), "Nails");
        var box = TestData.Container(first);
        var b = SearchApi.Add(box, "nails");
        var c = SearchApi.Add(box, "NAILS");
        await RoomsApi.SeedAsync(factory.ConnectionString, second, first);

        var results = (await SearchApi.SearchAsync(factory.ForHousehold(household).CreateClient(), "q=nails")).Results;

        Assert.Equal([b.Id, c.Id, a.Id], results.Select(result => result.Item.Id));
    }

    [Fact]
    public async Task Gives_the_item_and_where_it_is_with_no_level_for_a_container_alone()
    {
        var (client, container, room) = await SeedAsync(c => SearchApi.Add(c, "Nails", description: "Steel", category: "Tools", quantityOut: 20));

        var result = Assert.Single((await SearchApi.SearchAsync(client, "q=nails")).Results);

        var item = container.Items.Single();
        Assert.Equal(
            new ItemSearchResult(
                new ItemResponse(item.Id, container.Id, "Nails", 100, 20, "Steel", "Tools", null),
                room.Id,
                "Garage",
                container.Id,
                "Container 1",
                null),
            result);
    }

    [Fact]
    public async Task Gives_the_level_counted_from_1_without_gaps_in_a_stack()
    {
        var household = Guid.CreateVersion7();
        var room = TestData.Room(household);
        var bottom = TestData.Container(room);
        bottom.Name = "Bottom";
        var top = TestData.Container(room);
        top.Name = "Top";
        // A gap, as a DELETE of the middle container leaves it (step 5.4a).
        top.StackPosition = 5;
        SearchApi.Add(bottom, "Cable A");
        SearchApi.Add(top, "Cable B");
        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var results = (await SearchApi.SearchAsync(factory.ForHousehold(household).CreateClient(), "q=cable")).Results;

        Assert.Equal([("Bottom", (int?)1), ("Top", 2)], results.Select(result => (result.ContainerName, result.Level)));
    }

    [Fact]
    public async Task Gives_the_total_and_the_first_50_results()
    {
        var (client, _, room) = await SeedAsync(c =>
        {
            for (var n = 1; n <= 55; n++)
            {
                SearchApi.Add(c, $"Item {n}");
            }
        });

        var response = await SearchApi.SearchAsync(client, $"room={room.Id}");

        Assert.Equal(55, response.Total);
        Assert.Equal(50, response.Results.Count);
        Assert.Equal("Item 50", response.Results[^1].Item.Name);
    }

    [Fact]
    public async Task Pages_with_offset_and_limit_without_repeating_or_missing_a_result()
    {
        var (client, _, room) = await SeedAsync(c =>
        {
            foreach (var name in new[] { "b", "a", "B", "c", "A", "d", "C", "e", "a", "f" })
            {
                SearchApi.Add(c, name);
            }
        });
        var all = (await SearchApi.SearchAsync(client, $"room={room.Id}&limit=100")).Results.Select(r => r.Item.Id).ToList();

        var pages = new List<Guid>();
        foreach (var offset in new[] { 0, 4, 8 })
        {
            var page = await SearchApi.SearchAsync(client, $"room={room.Id}&offset={offset}&limit=4");
            Assert.Equal(10, page.Total);
            pages.AddRange(page.Results.Select(r => r.Item.Id));
        }

        Assert.Equal(all, pages);
        Assert.Equal(10, all.Distinct().Count());
    }

    [Theory]
    [InlineData("q=x&offset=-1", "offset", ItemSearchQuery.OffsetNegative)]
    [InlineData("q=x&limit=0", "limit", ItemSearchQuery.LimitOutOfRange)]
    [InlineData("q=x&limit=101", "limit", ItemSearchQuery.LimitOutOfRange)]
    public async Task Rejects_a_page_out_of_range(string query, string field, string message)
    {
        var response = await factory.CreateClient().GetAsync($"/api/items?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { [field] = [message] }, await RoomsApi.ReadErrorsAsync(response));
    }

    [Fact]
    public async Task Accepts_a_text_of_200_characters_and_rejects_201()
    {
        var client = factory.CreateClient();

        var fits = await client.GetAsync($"/api/items?q={new string('a', 200)}", Token);
        var tooLong = await client.GetAsync($"/api/items?q={new string('a', 201)}", Token);

        Assert.Equal(HttpStatusCode.OK, fits.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(new Dictionary<string, string[]> { ["q"] = [ItemSearchQuery.TextTooLong] }, await RoomsApi.ReadErrorsAsync(tooLong));
    }

    [Theory]
    [InlineData("room=abc", "room")]
    [InlineData("out=1", "out")]
    [InlineData("todo=yes", "todo")]
    [InlineData("offset=x", "offset")]
    public async Task Rejects_a_parameter_of_the_wrong_type(string query, string field)
    {
        var response = await factory.CreateClient().GetAsync($"/api/items?{query}", Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([field], (await RoomsApi.ReadErrorsAsync(response)).Keys);
    }

    [Fact]
    public async Task Never_lists_the_items_of_another_household()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        SearchApi.Add(TestData.Container(theirs), "Cable theirs");
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);
        var (client, _, _) = await SeedAsync(c => SearchApi.Add(c, "Cable mine"));

        Assert.Equal(["Cable mine"], await SearchApi.NamesAsync(client, "q=cable"));
    }

    [Fact]
    public async Task Counts_reads_the_page_and_the_containers_in_three_queries_limited_to_the_household()
    {
        var household = Guid.CreateVersion7();
        var room = TestData.Room(household);
        SearchApi.Add(TestData.Container(room), "Cable");
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        var sql = new SqlCapture();
        var client = factory.ForHousehold(household)
            .WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(sql)))
            .CreateClient();

        await SearchApi.SearchAsync(client, "q=cab+50%25");
        await SearchApi.SearchAsync(client, "q=cab");

        // The first search finds nothing (no third query); the second has the three.
        var commands = sql.Commands;
        foreach (var command in commands)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(command + Environment.NewLine);
        }

        Assert.Equal(5, commands.Count);
        Assert.All(commands, command => Assert.Contains("household_id", command));
        // "natural" is an SQL keyword (NATURAL JOIN), so EF quotes the name of the collation.
        Assert.Contains("COLLATE \"natural\"", commands[3]);
    }

    /// <summary>A room of a new household with one container, filled by <paramref name="fill"/>; and a client of that household.</summary>
    private async Task<(HttpClient Client, Domain.Containers.Container Container, Room Room)> SeedAsync(
        Action<Domain.Containers.Container> fill)
    {
        var household = Guid.CreateVersion7();
        var room = TestData.Room(household);
        var container = TestData.Container(room);
        fill(container);
        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return (factory.ForHousehold(household).CreateClient(), container, room);
    }
}
