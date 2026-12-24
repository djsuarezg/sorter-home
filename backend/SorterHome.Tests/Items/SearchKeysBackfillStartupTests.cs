using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SorterHome.Api.Items;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>
/// The background task that fills the search fields when the API starts. The API starts even when
/// the database cannot be reached; /api/health keeps answering 503 then; the search answers 503
/// (it is not ready) and works as soon as the task can reach the database.
/// </summary>
public sealed class SearchKeysBackfillStartupTests(PostgresServer server)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_api_starts_without_the_database_and_the_search_answers_503()
    {
        // Nothing listens on port 1: the connection is refused at once.
        await using var factory = new SorterHomeApiFactory(
            "Host=127.0.0.1;Port=1;Database=sorterhome;Username=sorterhome;Password=unused;Timeout=2");
        var client = WithShortWaits(factory).CreateClient();

        var health = await client.GetAsync("/api/health", Token);
        var search = await client.GetAsync("/api/items?q=cable", Token);
        var categories = await client.GetAsync("/api/categories", Token);
        var empty = await client.GetAsync("/api/items", Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("""{"status":"Unhealthy"}""", await health.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, search.StatusCode);
        Assert.Equal("application/problem+json", search.Content.Headers.ContentType?.MediaType);
        Assert.Equal("5", search.Headers.RetryAfter?.ToString());
        using var body = JsonDocument.Parse(await search.Content.ReadAsStringAsync(Token));
        Assert.Equal("The search is being prepared. Try again in a moment.", body.RootElement.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, categories.StatusCode);
        // An empty search needs no database: it lists nothing.
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
    }

    [Fact]
    public async Task The_search_works_once_the_database_can_be_reached()
    {
        // The database does not exist yet when the API starts: every try of the task fails.
        var name = "items_search_late";
        await using var factory = new SorterHomeApiFactory(server.ConnectionStringFor(name));
        var client = WithShortWaits(factory).CreateClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/items?q=cable", Token)).StatusCode);

        // Now it appears with an item of before the search fields: created at the first migration,
        // the item written, then the migration of step 5.4c. Until that last one adds the columns,
        // the task cannot finish, so it cannot miss the item.
        var connectionString = await server.EmptyDatabaseAsync(name);
        await using (var database = TestDatabase.Open(connectionString))
        {
            await database.Context.GetService<IMigrator>().MigrateAsync("20261120220530_CreateRoomsContainersItems", Token);
            await InsertItemAsync(connectionString, "USB Cable");
            await database.Context.Database.MigrateAsync(Token);
        }

        // The task tries again by itself; poll until the search answers (it normally takes well under a second).
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        HttpResponseMessage response;
        do
        {
            response = await client.GetAsync("/api/items?q=cable", Token);
        }
        while (response.StatusCode == HttpStatusCode.ServiceUnavailable && DateTime.UtcNow < deadline);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("USB Cable", await response.Content.ReadAsStringAsync(Token));
    }

    /// <summary>The API with waits of milliseconds, so the tests do not take seconds.</summary>
    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> WithShortWaits(SorterHomeApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<SearchKeysBackfillOptions>(options =>
            {
                options.FirstRetryDelay = TimeSpan.FromMilliseconds(50);
                options.MaxRetryDelay = TimeSpan.FromMilliseconds(200);
                options.SearchWait = TimeSpan.FromMilliseconds(200);
            })));

    private static async Task InsertItemAsync(string connectionString, string name)
    {
        var room = Guid.CreateVersion7();
        var container = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO rooms (id, household_id, name, width_mm, depth_mm) VALUES (@room, @household, 'Garage', 3658, 3048);
            INSERT INTO containers (id, room_id, type_id, name, x_mm, y_mm, rotation, stack_position)
                VALUES (@container, @room, 'tough-box-27-gal', 'Container 1', 0, 0, 0, 0);
            INSERT INTO items (id, container_id, position, name, quantity, quantity_out, description, category)
                VALUES (@item, @container, 0, @name, 1, 0, '', '');
            """,
            connection);
        command.Parameters.AddWithValue("room", room);
        command.Parameters.AddWithValue("household", Infrastructure.Households.FixedHousehold.FixedId);
        command.Parameters.AddWithValue("container", container);
        command.Parameters.AddWithValue("item", Guid.CreateVersion7());
        command.Parameters.AddWithValue("name", name);
        await command.ExecuteNonQueryAsync(Token);
    }
}
