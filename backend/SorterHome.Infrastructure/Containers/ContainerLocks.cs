using Microsoft.EntityFrameworkCore;
using SorterHome.Infrastructure.Database;

namespace SorterHome.Infrastructure.Containers;

/// <summary>
/// Locks the row of a container until the current transaction ends (SELECT ... FOR UPDATE). Every
/// write of an item that reads before it writes (POST, PUT and the operations of FR-10b) takes this
/// lock first, so two of them never read the same data at the same time: two new items never get
/// the same position, and two "take out" of the same item never lose one of the changes. It also
/// makes a DELETE of the container wait. Call it inside a transaction (BeginTransactionAsync).
/// </summary>
/// <remarks>
/// It never locks the room: the writes of items do not depend on the size of the room, and the
/// writes of containers (step 5.4a) lock the room first and the containers after, so the order of
/// the locks is always the same and two requests cannot wait for each other forever. Like
/// <see cref="Rooms.RoomLocks"/>, it does not filter by household on purpose; the queries that come
/// after it do. The interpolated values become SQL parameters.
/// </remarks>
public static class ContainerLocks
{
    public static Task LockContainerAsync(
        this SorterHomeDbContext db,
        Guid containerId,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM containers WHERE id = {containerId} FOR UPDATE",
            cancellationToken);

    /// <summary>Locks the container of an item (nothing when the item does not exist).</summary>
    public static Task LockContainerOfItemAsync(
        this SorterHomeDbContext db,
        Guid itemId,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM containers WHERE id = (SELECT container_id FROM items WHERE id = {itemId}) FOR UPDATE",
            cancellationToken);
}
