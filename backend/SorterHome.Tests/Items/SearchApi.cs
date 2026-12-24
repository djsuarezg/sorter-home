using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SorterHome.Api.Items;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Items;

namespace SorterHome.Tests.Items;

/// <summary>Small helpers for GET /api/items: build the items of a test and read the results.</summary>
internal static class SearchApi
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Adds an item at the end of the container (its position is the next one).</summary>
    public static Item Add(
        Container container,
        string name,
        string description = "",
        string category = "",
        int quantityOut = 0)
    {
        var item = new Item
        {
            Position = container.Items.Count,
            Name = name,
            Quantity = 100,
            QuantityOut = quantityOut,
            Description = description,
            Category = category,
        };
        container.Items.Add(item);
        return item;
    }

    /// <summary>Calls GET /api/items with this query string, checks the 200 and reads the answer.</summary>
    public static async Task<SearchItemsResponse> SearchAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/items?{query}", Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<SearchItemsResponse>(JsonSerializerOptions.Web, Token)
            ?? throw new InvalidOperationException("The body has no results.");
    }

    /// <summary>The names of the results, in their order.</summary>
    public static async Task<string[]> NamesAsync(HttpClient client, string query) =>
        [.. (await SearchAsync(client, query)).Results.Select(result => result.Item.Name)];
}
