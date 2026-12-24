using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>GET /api/categories: the categories in use, one spelling each, in the frontend's order.</summary>
public sealed class GetCategoriesTests(PostgresServer server) : IAsyncLifetime
{
    // The input, and the order that Node 24 (ICU 78.3) gave with the frontend's
    // a.localeCompare(b, 'en', { sensitivity: 'base' }) of usedCategories (item-category.ts).
    private static readonly string[] Categories =
    [
        "004E 0061 0076 0069 0064 0061 0064", // Navidad
        "0074 006F 006F 006C 0073", // tools
        "004A 0061 0072 0064 00ED 006E", // Jardín
        "0047 0061 0072 0064 0065 006E 0020 0054 006F 006F 006C 0073", // Garden Tools
        "0067 0061 0072 0064 0065 006E", // garden
        "0042 006F 0078 0020 0031 0030", // Box 10
        "0042 006F 0078 0020 0032", // Box 2
        "00C9 006C 0065 0063 0074 0072 0069 0071 0075 0065", // Électrique
        "0065 006C 0065 0063 0074 0072 0069 0063 0069 0074 0079", // electricity
        "005A 0069 006E 0063", // Zinc
        "0061 0020 0062", // a b
        "0061 0062", // ab
        "005F 006D 0069 0073 0063", // _misc
        "0028 006F 006C 0064 0029", // (old)
        "00D1", // Ñ
        "006E 0032", // n2
        "005A 0039", // Z9
        "005A 0031 0030", // Z10
    ];

    private static readonly string[] FrontendOrder =
    [
        "005F 006D 0069 0073 0063",
        "0028 006F 006C 0064 0029",
        "0061 0020 0062",
        "0061 0062",
        "0042 006F 0078 0020 0031 0030",
        "0042 006F 0078 0020 0032",
        "0065 006C 0065 0063 0074 0072 0069 0063 0069 0074 0079",
        "00C9 006C 0065 0063 0074 0072 0069 0071 0075 0065",
        "0067 0061 0072 0064 0065 006E",
        "0047 0061 0072 0064 0065 006E 0020 0054 006F 006F 006C 0073",
        "004A 0061 0072 0064 00ED 006E",
        "00D1",
        "006E 0032",
        "004E 0061 0076 0069 0064 0061 0064",
        "0074 006F 006F 006C 0073",
        "005A 0031 0030",
        "005A 0039",
        "005A 0069 006E 0063",
    ];

    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("categories_get"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Orders_the_categories_like_the_frontend()
    {
        var client = await SeedAsync([.. Categories.Select(CodePoints.Parse)]);

        var categories = await GetAsync(client);

        Assert.Equal(FrontendOrder, categories.Select(CodePoints.Of));
    }

    [Fact]
    public async Task Gives_one_spelling_per_category_the_first_in_ordinal_order()
    {
        var client = await SeedAsync(["navidad", "Navidad", "NAVIDAD", "Jardín", "jardin"]);

        Assert.Equal(["Jardín", "NAVIDAD"], await GetAsync(client));
    }

    [Fact]
    public async Task Leaves_out_the_items_without_a_category_also_a_category_of_marks_only()
    {
        var client = await SeedAsync(["", CodePoints.Parse("0301"), "Tools"]);

        Assert.Equal(["Tools"], await GetAsync(client));
    }

    [Fact]
    public async Task Gives_an_empty_list_when_no_item_has_a_category()
    {
        var client = await SeedAsync([""]);

        var response = await client.GetAsync("/api/categories", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task Leaves_out_the_categories_of_another_household()
    {
        var theirs = TestData.Room(Guid.CreateVersion7());
        SearchApi.Add(TestData.Container(theirs), "Rake", category: "Theirs");
        await RoomsApi.SeedAsync(factory.ConnectionString, theirs);
        var client = await SeedAsync(["Mine"]);

        Assert.Equal(["Mine"], await GetAsync(client));
    }

    /// <summary>One item per category in a new household, and a client of that household.</summary>
    private async Task<HttpClient> SeedAsync(string[] categories)
    {
        var household = Guid.CreateVersion7();
        var room = TestData.Room(household);
        var container = TestData.Container(room);
        foreach (var category in categories)
        {
            SearchApi.Add(container, "Thing", category: category);
        }

        await RoomsApi.SeedAsync(factory.ConnectionString, room);
        return factory.ForHousehold(household).CreateClient();
    }

    private static async Task<string[]> GetAsync(HttpClient client) =>
        await client.GetFromJsonAsync<string[]>("/api/categories", JsonSerializerOptions.Web, Token)
        ?? throw new InvalidOperationException("The body has no categories.");
}
