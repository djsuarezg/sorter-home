using Microsoft.EntityFrameworkCore;
using SorterHome.Domain.Items;
using SorterHome.Infrastructure.Database;

namespace SorterHome.Infrastructure.Items;

/// <summary>
/// Computes the search fields of the items saved with an older version of the rules (or before the
/// fields existed: the migration of step 5.4c leaves them empty with version 0). The keys need C#
/// (<see cref="TextKey"/>), so a migration cannot fill them: the API runs this when it starts.
/// </summary>
public static class ItemSearchKeys
{
    public const int BatchSize = 500;

    /// <summary>The comment at the start of the SQL of this task, so its commands can be told apart in logs and tests.</summary>
    public const string QueryTag = "search keys backfill";

    /// <summary>
    /// One pass over every item whose version is lower than <see cref="SearchKeys.CurrentVersion"/>,
    /// in batches, in the order of the ids. It reads every household on purpose
    /// (<c>IgnoreQueryFilters</c>): it is maintenance of the whole table, not a request of a user.
    /// Each row is updated only if its name, description and category are still the ones that were
    /// read; if another save changed them meanwhile, the row is skipped, because that save already
    /// wrote keys of the new texts (or a later pass will). Running it twice changes nothing.
    /// </summary>
    public static async Task<SearchKeysPass> UpdateStaleAsync(SorterHomeDbContext db, CancellationToken cancellationToken)
    {
        var updated = 0;
        // An updated row is no longer stale, so each batch takes the first stale rows again. A row
        // that was skipped stays stale only if it was changed without SaveChanges; it is left out
        // for the rest of this pass, so the pass always ends.
        var skippedIds = new List<Guid>();
        while (true)
        {
            var batch = await db.Items.IgnoreQueryFilters()
                .TagWith(QueryTag)
                .Where(item => item.SearchKeysVersion < SearchKeys.CurrentVersion && !skippedIds.Contains(item.Id))
                .OrderBy(item => item.Id)
                .Take(BatchSize)
                .Select(item => new { item.Id, item.Name, item.Description, item.Category })
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return new SearchKeysPass(updated, skippedIds.Count);
            }

            foreach (var row in batch)
            {
                var fields = SearchKeys.For(row.Name, row.Description, row.Category);
                var changed = await db.Items.IgnoreQueryFilters()
                    .TagWith(QueryTag)
                    .Where(item => item.Id == row.Id
                        && item.Name == row.Name
                        && item.Description == row.Description
                        && item.Category == row.Category
                        && item.SearchKeysVersion < SearchKeys.CurrentVersion)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(item => item.NameKey, fields.NameKey)
                            .SetProperty(item => item.DescriptionKey, fields.DescriptionKey)
                            .SetProperty(item => item.CategoryKey, fields.CategoryKey)
                            .SetProperty(item => item.HasDefaultName, fields.HasDefaultName)
                            .SetProperty(item => item.SearchKeysVersion, SearchKeys.CurrentVersion),
                        cancellationToken);
                if (changed == 1)
                {
                    updated++;
                }
                else
                {
                    skippedIds.Add(row.Id);
                }
            }
        }
    }
}

/// <summary>What one pass did: rows updated, and rows skipped because they changed meanwhile.</summary>
public sealed record SearchKeysPass(int Updated, int Skipped);
