using System.Net;
using Microsoft.AspNetCore.Hosting;
using SorterHome.Tests.Api;

namespace SorterHome.Tests.OpenApi;

/// <summary>The OpenAPI document that .NET generates exists only in Development.</summary>
public sealed class OpenApiDocumentTests : IAsyncDisposable
{
    // The document never touches the database, but the API needs a connection string to start.
    private readonly SorterHomeApiFactory factory = new(SorterHomeApiFactory.Unused);

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Describes_the_health_endpoint_in_development()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();

        var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "\"/api/health\"",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Describes_the_rooms_endpoints_in_development()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Contains("\"/api/rooms\"", document);
        Assert.Contains("\"/api/rooms/{id}\"", document);
        Assert.Contains("\"RoomResponse\"", document);
    }

    [Fact]
    public async Task Describes_the_containers_endpoints_in_development()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Contains("\"/api/rooms/{roomId}/containers\"", document);
        Assert.Contains("\"/api/rooms/{roomId}/containers/layout\"", document);
        Assert.Contains("\"/api/containers/{id}\"", document);
        Assert.Contains("\"ContainerResponse\"", document);
        Assert.Contains("\"UpdateContainerLayoutRequest\"", document);
    }

    [Fact]
    public async Task Describes_the_items_endpoints_in_development()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Contains("\"/api/containers/{containerId}/items\"", document);
        Assert.Contains("\"/api/items/{id}\"", document);
        Assert.Contains("\"/api/items/{id}/take-out\"", document);
        Assert.Contains("\"/api/items/{id}/put-back\"", document);
        Assert.Contains("\"/api/items/{id}/use-inside\"", document);
        Assert.Contains("\"/api/items/{id}/use-out\"", document);
        Assert.Contains("\"ItemResponse\"", document);
        Assert.Contains("\"ItemUnitsRequest\"", document);
    }

    [Fact]
    public async Task Describes_the_search_and_the_categories_in_development()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();

        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Contains("\"/api/items\"", document);
        Assert.Contains("\"/api/categories\"", document);
        Assert.Contains("\"SearchItemsResponse\"", document);
        Assert.Contains("\"ItemSearchResult\"", document);
    }

    [Fact]
    public async Task Does_not_exist_in_production()
    {
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"))
            .CreateClient();

        var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
