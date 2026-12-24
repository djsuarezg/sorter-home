using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SorterHome.Infrastructure.Database;

namespace SorterHome.Api.Items;

/// <summary>
/// The categories in use by the items of the current household (there is no separate list of
/// categories: "Item fields"). They feed the "Category" filter of the search (FR-11) and the
/// suggestions of the item form (FR-9).
/// </summary>
[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(
    SorterHomeDbContext db,
    SearchReadiness searchReadiness,
    IOptions<SearchKeysBackfillOptions> searchOptions) : ControllerBase
{
    /// <summary>
    /// One spelling per category (compared like categories are: case, accents and repeated spaces
    /// ignored), the first in ordinal order when there are several, like the rule of step 5.4b. They
    /// are ordered like the frontend's <c>usedCategories</c> (case and accents ignored, no numeric
    /// order) by an ICU collation of PostgreSQL, so the order does not depend on how .NET runs.
    /// Answers 503 while the search fields are still being prepared at startup.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<string>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IEnumerable<string>>> GetAll(CancellationToken cancellationToken)
    {
        if (!await searchReadiness.WaitAsync(searchOptions.Value.SearchWait, cancellationToken))
        {
            Response.Headers.RetryAfter = "5";
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "The search is being prepared. Try again in a moment.");
        }

        return await db.Items
            .Where(item => item.CategoryKey != "")
            .GroupBy(item => item.CategoryKey)
            .Select(group => group.Min(item => EF.Functions.Collate(item.Category, "C"))!)
            .OrderBy(category => EF.Functions.Collate(category, SorterHomeDbContext.CategoryCollation))
            .ThenBy(category => EF.Functions.Collate(category, "C"))
            .ToListAsync(cancellationToken);
    }
}
