using SorterHome.Tests.Api;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>
/// The natural order of the search against the frontend's own order. The expected order was
/// produced with Node 24 (ICU 78.3) by <c>[...names].sort(compareItemNames)</c>, the function of
/// frontend/src/app/core/item.model.ts (<c>Intl.Collator('en', { sensitivity: 'base', numeric: true })</c>),
/// with the names in the order below. Names that the collator sees as equal keep that order, in the
/// frontend because the sort is stable and here because the stored position breaks the tie. The
/// names are written as code points (see <see cref="CodePoints"/>).
/// </summary>
public sealed class SearchOrderParityTests(PostgresServer server) : IAsyncLifetime
{
    private static readonly string[] Names =
    [
        "0049 0074 0065 006D 0020 0031 0030", // Item 10
        "0069 0074 0065 006D 0020 0032", // item 2
        "0049 0074 0065 006D 0020 0031", // Item 1
        "0043 0061 0062 006C 0065", // Cable
        "0063 0061 0062 006C 0065", // cable
        "0043 00E1 006D 0061 0072 0061", // Cámara
        "0063 0061 006D 0061 0072 0061 0020 0032", // camara 2
        "0043 0061 006D 0061 0072 0061 0020 0031 0030", // Camara 10
        "005A 0069 0070 0020 0074 0069 0065 0073", // Zip ties
        "00E9 0063 006C 0061 0069 0072", // éclair
        "0045 0063 006C 0061 0069 0072", // Eclair
        "0061 002D 0062", // a-b
        "0061 0062", // ab
        "0061 0020 0062", // a b
        "0042 006F 0078 0020 0023 0033", // Box #3
        "0042 006F 0078 0020 0033", // Box 3
        "00C5 006E 0067 0073 0074 0072 00F6 006D", // Ångström
        "0061 006E 0067 0073 0074 0072 006F 006D", // angstrom
        "00D1 0061 006E 0064 00FA", // Ñandú
        "006E 0061 006E 0064 0075", // nandu
        "0034 0032", // 42
        "0037", // 7
        "0049 0074 0065 006D 0020 0030 0032", // Item 02
        "0049 0074 0065 006D 0020 0032 0061", // Item 2a
        "0053 0074 0072 0061 00DF 0065", // Straße
        "0053 0074 0072 0061 0073 0073 0065", // Strasse
        "005A 0031 0030", // Z10
        "005A 0039", // Z9
        "00D8 0072 0065", // Øre
        "004F 0072 0065", // Ore
        "03A9 006D 0065 0067 0061", // Omega
        "0041 006C 0070 0068 0061", // Alpha
        "1F4E6 0020 0042 006F 0078", // package emoji, Box
        "005F 0075 006E 0064 0065 0072", // _under
        "0028 0070 0061 0072 0065 006E 0029", // (paren)
    ];

    private static readonly string[] FrontendOrder =
    [
        "005F 0075 006E 0064 0065 0072",
        "0028 0070 0061 0072 0065 006E 0029",
        "1F4E6 0020 0042 006F 0078",
        "0037",
        "0034 0032",
        "0061 0020 0062",
        "0061 002D 0062",
        "0061 0062",
        "0041 006C 0070 0068 0061",
        "00C5 006E 0067 0073 0074 0072 00F6 006D",
        "0061 006E 0067 0073 0074 0072 006F 006D",
        "0042 006F 0078 0020 0023 0033",
        "0042 006F 0078 0020 0033",
        "0043 0061 0062 006C 0065",
        "0063 0061 0062 006C 0065",
        "0043 00E1 006D 0061 0072 0061",
        "0063 0061 006D 0061 0072 0061 0020 0032",
        "0043 0061 006D 0061 0072 0061 0020 0031 0030",
        "00E9 0063 006C 0061 0069 0072",
        "0045 0063 006C 0061 0069 0072",
        "0049 0074 0065 006D 0020 0031",
        "0069 0074 0065 006D 0020 0032",
        "0049 0074 0065 006D 0020 0030 0032",
        "0049 0074 0065 006D 0020 0032 0061",
        "0049 0074 0065 006D 0020 0031 0030",
        "00D1 0061 006E 0064 00FA",
        "006E 0061 006E 0064 0075",
        "00D8 0072 0065",
        "004F 0072 0065",
        "0053 0074 0072 0061 00DF 0065",
        "0053 0074 0072 0061 0073 0073 0065",
        "005A 0039",
        "005A 0031 0030",
        "005A 0069 0070 0020 0074 0069 0065 0073",
        "03A9 006D 0065 0067 0061",
    ];

    private SorterHomeApiFactory factory = null!;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_search_order"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Orders_the_names_like_the_frontend()
    {
        var household = Guid.CreateVersion7();
        var room = TestData.Room(household);
        var container = TestData.Container(room);
        foreach (var name in Names)
        {
            SearchApi.Add(container, CodePoints.Parse(name));
        }

        await RoomsApi.SeedAsync(factory.ConnectionString, room);

        var names = await SearchApi.NamesAsync(factory.ForHousehold(household).CreateClient(), $"room={room.Id}&limit=100");

        Assert.Equal(FrontendOrder, names.Select(CodePoints.Of));
    }
}
