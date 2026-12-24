using Microsoft.EntityFrameworkCore;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Households;
using SorterHome.Domain.Items;
using SorterHome.Domain.Rooms;

namespace SorterHome.Infrastructure.Database;

/// <summary>
/// The database of the app: rooms, their containers and the items inside them. The mapping of
/// each entity is in its feature folder (<c>Rooms/RoomConfiguration.cs</c>, and so on).
/// </summary>
public sealed class SorterHomeDbContext(
    DbContextOptions<SorterHomeDbContext> options,
    ICurrentHousehold currentHousehold) : DbContext(options)
{
    /// <summary>The name of the query filter that limits every query to the current household.</summary>
    public const string HouseholdFilter = "Household";

    /// <summary>
    /// ICU collation for the "natural" order of item names (FR-11 and the item list of FR-9): case
    /// and accents ignored, numbers by their value ("Item 2" before "Item 10"). It is the frontend's
    /// <c>Intl.Collator('en', { sensitivity: 'base', numeric: true })</c>: change both together.
    /// </summary>
    public const string NaturalCollation = "natural";

    /// <summary>
    /// ICU collation for the order of the categories: case and accents ignored, no numeric order.
    /// It is the frontend's <c>localeCompare(b, 'en', { sensitivity: 'base' })</c> of
    /// <c>usedCategories</c>. It lives in the database so that the order does not depend on the
    /// globalization mode of .NET.
    /// </summary>
    public const string CategoryCollation = "category_order";

    /// <summary>Read by the query filters each time a query runs on this context.</summary>
    private Guid HouseholdId => currentHousehold.Id;

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<Container> Containers => Set<Container>();

    public DbSet<Item> Items => Set<Item>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SorterHomeDbContext).Assembly);

        // Non-deterministic ICU collations: "ks-level1" compares only the base letters (no case, no
        // accents) and "kn-true" compares numbers by their value. Only used to order.
        modelBuilder.HasCollation(NaturalCollation, locale: "en-u-kn-true-ks-level1", provider: "icu", deterministic: false);
        modelBuilder.HasCollation(CategoryCollation, locale: "en-u-ks-level1", provider: "icu", deterministic: false);

        // Every query sees only the data of the current household. Containers and items reach it
        // through their room. Bypassing it (IgnoreQueryFilters) must be a deliberate decision.
        modelBuilder.Entity<Room>()
            .HasQueryFilter(HouseholdFilter, room => room.HouseholdId == HouseholdId);
        modelBuilder.Entity<Container>()
            .HasQueryFilter(HouseholdFilter, container => container.Room!.HouseholdId == HouseholdId);
        modelBuilder.Entity<Item>()
            .HasQueryFilter(HouseholdFilter, item => item.Container!.Room!.HouseholdId == HouseholdId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplySearchKeys();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplySearchKeys();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Computes the search fields of every item that is added or changed (step 5.4c), so they are
    /// never out of step with its texts, whoever saves it: the API, the tests or future code. EF
    /// sends a field only when its value changed, so a take out does not rewrite the keys. Writes
    /// that skip SaveChanges (ExecuteUpdate, plain SQL) do not get them: never write items that way
    /// in the application; the background task of the API repairs such rows by their version.
    /// </summary>
    private void ApplySearchKeys()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<Item>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                SearchKeys.Apply(entry.Entity);
            }
        }
    }
}
