using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SorterHome.Api.Items;
using SorterHome.Domain.Items;
using SorterHome.Tests.Database;
using SorterHome.Tests.Rooms;

namespace SorterHome.Tests.Items;

/// <summary>
/// Small helpers to call the items endpoints with exact JSON and to read their answers. The JSON
/// body and the errors are read with the helpers of <see cref="RoomsApi"/>.
/// </summary>
internal static class ItemsApi
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static string ContainerUrl(Guid containerId) => $"/api/containers/{containerId}/items";

    public static string Url(Guid id) => $"/api/items/{id}";

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid containerId, string json) =>
        client.PostAsync(ContainerUrl(containerId), RoomsApi.Json(json), Token);

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, string json) =>
        client.PutAsync(Url(id), RoomsApi.Json(json), Token);

    /// <summary>One of the operations of FR-10b: "take-out", "put-back", "use-inside" or "use-out".</summary>
    public static Task<HttpResponseMessage> OperateAsync(HttpClient client, Guid id, string operation, string json) =>
        client.PostAsync($"{Url(id)}/{operation}", RoomsApi.Json(json), Token);

    public static async Task<ItemResponse> ReadItemAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<ItemResponse>(JsonSerializerOptions.Web, Token)
        ?? throw new InvalidOperationException("The body has no item.");

    public static async Task<ItemResponse[]> ReadItemsAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<ItemResponse[]>(JsonSerializerOptions.Web, Token)
        ?? throw new InvalidOperationException("The body has no items.");

    /// <summary>
    /// Saves a room with one container and one item directly in the database, and returns the item
    /// (its <see cref="Item.Container"/> leads to the container and to its room).
    /// </summary>
    public static async Task<Item> SeedItemAsync(
        string connectionString,
        int quantity = 100,
        int quantityOut = 0,
        string category = "",
        Guid? householdId = null)
    {
        var room = TestData.Room(householdId);
        var item = TestData.Item(TestData.Container(room));
        item.Quantity = quantity;
        item.QuantityOut = quantityOut;
        item.Category = category;
        await RoomsApi.SeedAsync(connectionString, room);
        return item;
    }

    /// <summary>The item as it is saved, whatever its household (null when it does not exist).</summary>
    public static async Task<Item?> FindSavedAsync(string connectionString, Guid id)
    {
        await using var database = TestDatabase.Open(connectionString);
        return await database.Context.Items.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id, Token);
    }
}
