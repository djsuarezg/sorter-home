using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SorterHome.Domain.Items;
using SorterHome.Infrastructure.Database;
using SorterHome.Infrastructure.Items;
using SorterHome.Tests.Api;
using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>
/// The stored search fields of the items (step 5.4c): every save through EF computes them, and the
/// background pass fills the rows that do not have them (the rows of before the migration, or rows
/// written with plain SQL), without overwriting a row that another save changed meanwhile.
/// </summary>
public sealed class ItemSearchKeysTests(PostgresServer server) : IAsyncLifetime
{
    private const string FirstMigration = "20261120220530_CreateRoomsContainersItems";

    private SorterHomeApiFactory factory = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        factory = new SorterHomeApiFactory(await server.MigratedDatabaseAsync("items_search_keys"));

    public ValueTask DisposeAsync() => factory.DisposeAsync();

    [Fact]
    public async Task Post_and_put_save_the_search_fields_and_the_operations_keep_them()
    {
        var container = (await ItemsApi.SeedItemAsync(factory.ConnectionString)).ContainerId;
        var client = factory.CreateClient();

        var created = await ItemsApi.ReadItemAsync(await ItemsApi.PostAsync(
            client,
            container,
            """{"quantity":3,"description":"Black\n\nUSB  cable","category":" Jardín "}"""));
        var afterPost = await ItemsApi.FindSavedAsync(factory.ConnectionString, created.Id);

        Assert.Equal(
            ("item 1", "black usb cable", "jardin", true, SearchKeys.CurrentVersion),
            (afterPost!.NameKey, afterPost.DescriptionKey, afterPost.CategoryKey, afterPost.HasDefaultName, afterPost.SearchKeysVersion));

        await ItemsApi.PutAsync(client, created.Id, """{"name":"Cámara","quantity":3}""");
        var afterPut = await ItemsApi.FindSavedAsync(factory.ConnectionString, created.Id);

        Assert.Equal(("camara", "", "", false), (afterPut!.NameKey, afterPut.DescriptionKey, afterPut.CategoryKey, afterPut.HasDefaultName));

        await ItemsApi.OperateAsync(client, created.Id, "take-out", """{"units":2}""");
        var afterTakeOut = await ItemsApi.FindSavedAsync(factory.ConnectionString, created.Id);

        Assert.Equal(("camara", 2), (afterTakeOut!.NameKey, afterTakeOut.QuantityOut));
    }

    [Fact]
    public async Task The_pass_fills_the_rows_that_existed_before_the_migration()
    {
        var connectionString = await server.EmptyDatabaseAsync("items_search_keys_upgrade");
        await using var database = TestDatabase.Open(connectionString);
        await database.Context.GetService<IMigrator>().MigrateAsync(FirstMigration, Token);
        var item = Guid.CreateVersion7();
        await InsertItemAsync(connectionString, item, "Item 7", "Black\nCABLE", "  Jardín ");

        await database.Context.Database.MigrateAsync(Token);
        var before = await FindAsync(connectionString, item);
        var pass = await ItemSearchKeys.UpdateStaleAsync(database.Context, Token);
        var after = await FindAsync(connectionString, item);

        Assert.Equal(("", 0), (before.NameKey, before.SearchKeysVersion));
        Assert.Equal(new SearchKeysPass(1, 0), pass);
        Assert.Equal(
            ("item 7", "black cable", "jardin", true, SearchKeys.CurrentVersion),
            (after.NameKey, after.DescriptionKey, after.CategoryKey, after.HasDefaultName, after.SearchKeysVersion));
    }

    [Fact]
    public async Task A_second_pass_changes_nothing()
    {
        var connectionString = await server.MigratedDatabaseAsync("items_search_keys_twice");
        await InsertItemAsync(connectionString, Guid.CreateVersion7(), "Nails", "", "");
        await using var database = TestDatabase.Open(connectionString);

        await ItemSearchKeys.UpdateStaleAsync(database.Context, Token);
        var second = await ItemSearchKeys.UpdateStaleAsync(database.Context, Token);

        Assert.Equal(new SearchKeysPass(0, 0), second);
    }

    [Fact]
    public async Task The_pass_skips_a_row_that_another_save_changed_after_it_was_read()
    {
        var connectionString = await server.MigratedDatabaseAsync("items_search_keys_concurrent");
        var item = Guid.CreateVersion7();
        await InsertItemAsync(connectionString, item, "Old name", "", "");
        var options = new DbContextOptionsBuilder<SorterHomeDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new SaveAnotherNameBeforeTheUpdate(connectionString, item))
            .Options;
        await using var db = new SorterHomeDbContext(options, new TestHousehold(Guid.CreateVersion7()));

        var pass = await ItemSearchKeys.UpdateStaleAsync(db, Token);

        Assert.Equal(new SearchKeysPass(0, 1), pass);
        var saved = await FindAsync(connectionString, item);
        // The keys of the other save stay: not the keys of "Old name".
        Assert.Equal(("New name", "new name", SearchKeys.CurrentVersion), (saved.Name, saved.NameKey, saved.SearchKeysVersion));
    }

    /// <summary>An item written with plain SQL: its search fields keep their defaults ('' and version 0).</summary>
    private static async Task InsertItemAsync(string connectionString, Guid itemId, string name, string description, string category)
    {
        var roomId = Guid.CreateVersion7();
        var containerId = Guid.CreateVersion7();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO rooms (id, household_id, name, width_mm, depth_mm) VALUES (@room, @room, 'Garage', 3658, 3048);
            INSERT INTO containers (id, room_id, type_id, name, x_mm, y_mm, rotation, stack_position)
                VALUES (@container, @room, 'tough-box-27-gal', 'Container 1', 0, 0, 0, 0);
            INSERT INTO items (id, container_id, position, name, quantity, quantity_out, description, category)
                VALUES (@item, @container, 0, @name, 1, 0, @description, @category);
            """,
            connection);
        command.Parameters.AddWithValue("room", roomId);
        command.Parameters.AddWithValue("container", containerId);
        command.Parameters.AddWithValue("item", itemId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("description", description);
        command.Parameters.AddWithValue("category", category);
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<Item> FindAsync(string connectionString, Guid id)
    {
        await using var database = TestDatabase.Open(connectionString);
        return await database.Context.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(item => item.Id == id, Token);
    }

    /// <summary>
    /// Just before the pass updates the row, another connection saves the item with a new name and
    /// its keys, as the API of another instance would. The update of the pass must then not match.
    /// </summary>
    private sealed class SaveAnotherNameBeforeTheUpdate(string connectionString, Guid itemId) : DbCommandInterceptor
    {
        private bool done;

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (!done && command.CommandText.Contains("UPDATE items", StringComparison.Ordinal))
            {
                done = true;
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var save = new NpgsqlCommand(
                    "UPDATE items SET name = 'New name', name_key = 'new name', search_keys_version = @version WHERE id = @id",
                    connection);
                save.Parameters.AddWithValue("version", SearchKeys.CurrentVersion);
                save.Parameters.AddWithValue("id", itemId);
                await save.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }
}
