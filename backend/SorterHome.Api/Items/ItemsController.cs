using System.Linq.Expressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SorterHome.Api.Validation;
using SorterHome.Domain.Containers;
using SorterHome.Domain.Items;
using SorterHome.Domain.Validation;
using SorterHome.Infrastructure.Containers;
using SorterHome.Infrastructure.Database;

namespace SorterHome.Api.Items;

/// <summary>
/// The items of the containers of the current household. The routes are nested under the
/// container only where the container is needed (list, create); an item never changes container.
/// The rules live in <see cref="Item"/>; this controller only reads and writes. Every query goes
/// through the household filter, so an item or container of another household answers 404. Every
/// write that reads before it writes locks the row of the container first
/// (<see cref="ContainerLocks"/>), inside a transaction.
/// </summary>
[ApiController]
[Route("api")]
public sealed class ItemsController(
    SorterHomeDbContext db,
    SearchReadiness searchReadiness,
    IOptions<SearchKeysBackfillOptions> searchOptions) : ControllerBase
{
    private static readonly Expression<Func<Item, ItemResponse>> ToResponse = item => new ItemResponse(
        item.Id,
        item.ContainerId,
        item.Name,
        item.Quantity,
        item.QuantityOut,
        item.Description,
        item.Category,
        item.PhotoId);

    /// <summary>The items of a container, in the stored order (the order they were added in).</summary>
    [HttpGet("containers/{containerId:guid}/items")]
    [ProducesResponseType<IEnumerable<ItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IEnumerable<ItemResponse>>> GetAll(
        Guid containerId,
        CancellationToken cancellationToken)
    {
        if (!await db.Containers.AnyAsync(container => container.Id == containerId, cancellationToken))
        {
            return NotFound();
        }

        return await db.Items
            .Where(item => item.ContainerId == containerId)
            .OrderBy(item => item.Position)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The search of FR-11 over the items of every room: the words of <paramref name="q"/> must all
    /// be in the name or the description (case, accents and repeated spaces ignored), and every
    /// filter that is set must match. With no words and no filter nothing is listed. The results
    /// come first those with every word in the name, then by name in natural order, and then in the
    /// stored order (room, container, position). A room or a category that does not exist just
    /// gives no results. Answers 503 while the search fields are still being prepared at startup.
    /// </summary>
    [HttpGet("items")]
    [ProducesResponseType<SearchItemsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<SearchItemsResponse>> Search(
        [FromQuery] string? q,
        [FromQuery] string? category,
        [FromQuery] bool? nocategory,
        [FromQuery] Guid? room,
        [FromQuery(Name = "out")] bool? outOfContainer,
        [FromQuery] bool? todo,
        [FromQuery] int? offset,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var result = ItemSearchQuery.Create(q, category, nocategory, room, outOfContainer, todo, offset, limit);
        if (result.Value is not { } query)
        {
            return this.ValidationProblem(result.Errors);
        }

        if (query.IsEmpty)
        {
            return new SearchItemsResponse(0, []);
        }

        if (!await searchReadiness.WaitAsync(searchOptions.Value.SearchWait, cancellationToken))
        {
            return SearchNotReady();
        }

        var items = Filtered(query);
        var total = await items.CountAsync(cancellationToken);
        var ordered = query.Words.Count > 0
            ? items.OrderByDescending(AllWordsInName(query.Words)).ThenBy(item => EF.Functions.Collate(item.Name, SorterHomeDbContext.NaturalCollation))
            : items.OrderBy(item => EF.Functions.Collate(item.Name, SorterHomeDbContext.NaturalCollation));
        var page = await ordered
            .ThenBy(item => item.Container!.RoomId)
            .ThenBy(item => item.ContainerId)
            .ThenBy(item => item.Position)
            .ThenBy(item => item.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(item => new
            {
                Item = new ItemResponse(
                    item.Id,
                    item.ContainerId,
                    item.Name,
                    item.Quantity,
                    item.QuantityOut,
                    item.Description,
                    item.Category,
                    item.PhotoId),
                item.Container!.RoomId,
                RoomName = item.Container.Room!.Name,
                ContainerName = item.Container.Name,
            })
            .ToListAsync(cancellationToken);

        // The levels need every container of the rooms of the page: one more query.
        var roomIds = page.Select(row => row.RoomId).Distinct().ToList();
        var levels = roomIds.Count == 0
            ? new Dictionary<Guid, int?>()
            : StackLevels.Of(await db.Containers
                .Where(container => roomIds.Contains(container.RoomId))
                .Select(container => new StackMember(
                    container.Id,
                    container.RoomId,
                    container.XMm,
                    container.YMm,
                    container.Rotation,
                    container.StackPosition))
                .ToListAsync(cancellationToken));

        return new SearchItemsResponse(
            total,
            [.. page.Select(row => new ItemSearchResult(
                row.Item,
                row.RoomId,
                row.RoomName,
                row.Item.ContainerId,
                row.ContainerName,
                levels.GetValueOrDefault(row.Item.ContainerId)))]);
    }

    [HttpGet("items/{id:guid}")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ItemResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        var item = await FindResponseAsync(id, cancellationToken);
        return item is null ? NotFound() : item;
    }

    /// <summary>Adds an item at the end of the stored order. Without a name it gets "Item N".</summary>
    [HttpPost("containers/{containerId:guid}/items")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ItemResponse>> Create(
        Guid containerId,
        CreateItemRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockContainerAsync(containerId, cancellationToken);
        var container = await db.Containers.SingleOrDefaultAsync(c => c.Id == containerId, cancellationToken);
        if (container is null)
        {
            return NotFound();
        }

        var itemsOfContainer = db.Items.Where(item => item.ContainerId == containerId);
        // With the container locked, no other request can take this position meanwhile.
        var position = (await itemsOfContainer.MaxAsync(item => (int?)item.Position, cancellationToken) ?? -1) + 1;
        var names = await itemsOfContainer.Select(item => item.Name).ToListAsync(cancellationToken);
        var categories = await CategoriesInUseAsync(exceptItemId: null, cancellationToken);
        var result = Item.Create(
            container,
            position,
            names,
            categories,
            request.Name,
            request.Quantity,
            request.Description,
            request.Category);
        if (result.Value is not { } item)
        {
            return this.ValidationProblem(result.Errors);
        }

        db.Items.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = new ItemResponse(
            item.Id,
            item.ContainerId,
            item.Name,
            item.Quantity,
            item.QuantityOut,
            item.Description,
            item.Category,
            item.PhotoId);
        return CreatedAtAction(nameof(Get), new { id = item.Id }, response);
    }

    /// <summary>
    /// Changes the name, the quantity, the description and the category: the whole item (a missing
    /// description or category becomes empty). The units out change only with the operations.
    /// </summary>
    [HttpPut("items/{id:guid}")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ItemResponse>> Update(
        Guid id,
        UpdateItemRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(
            id,
            async item => item.Update(
                await CategoriesInUseAsync(exceptItemId: id, cancellationToken),
                request.Name,
                request.Quantity,
                request.Description,
                request.Category),
            cancellationToken);

    /// <summary>Take out: from 1 to the units inside go out of the container.</summary>
    [HttpPost("items/{id:guid}/take-out")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ItemResponse>> TakeOut(
        Guid id,
        ItemUnitsRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, item => Task.FromResult(item.TakeOut(request.Units)), cancellationToken);

    /// <summary>Put back: from 1 to the units out return to the container.</summary>
    [HttpPost("items/{id:guid}/put-back")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ItemResponse>> PutBack(
        Guid id,
        ItemUnitsRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, item => Task.FromResult(item.PutBack(request.Units)), cancellationToken);

    /// <summary>Mark as used from inside: from 1 to the units inside are used; the units out do not change.</summary>
    [HttpPost("items/{id:guid}/use-inside")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ItemResponse>> UseInside(
        Guid id,
        ItemUnitsRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, item => Task.FromResult(item.UseInside(request.Units)), cancellationToken);

    /// <summary>Used: from 1 to the units out will not return; the quantity and the units out go down.</summary>
    [HttpPost("items/{id:guid}/use-out")]
    [Consumes("application/json")]
    [ProducesResponseType<ItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ItemResponse>> UseOut(
        Guid id,
        ItemUnitsRequest request,
        CancellationToken cancellationToken) =>
        ChangeAsync(id, item => Task.FromResult(item.UseOut(request.Units)), cancellationToken);

    /// <summary>
    /// Deletes an item. The positions of the other items do not change (a gap stays). Its photo is
    /// cleaned in step 5.5.
    /// </summary>
    [HttpDelete("items/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await db.Items.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? NotFound() : NoContent();
    }

    /// <summary>
    /// The common steps of PUT and the operations: lock the container of the item, read the item,
    /// apply the Domain change, and save. Answers the saved item, 400 with the errors, or 404 when
    /// the item does not exist (also when it was deleted while the request waited or saved).
    /// </summary>
    private async Task<ActionResult<ItemResponse>> ChangeAsync(
        Guid id,
        Func<Item, Task<IReadOnlyList<ValidationError>>> change,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockContainerOfItemAsync(id, cancellationToken);
        var item = await db.Items.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (item is null)
        {
            return NotFound();
        }

        var errors = await change(item);
        if (errors.Count > 0)
        {
            return this.ValidationProblem(errors);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The item was deleted after it was read and before it was saved (a DELETE does not
            // wait for the lock of the container).
            return NotFound();
        }

        await transaction.CommitAsync(cancellationToken);
        var response = await FindResponseAsync(id, cancellationToken);
        return response is null ? NotFound() : response;
    }

    /// <summary>
    /// The different spellings of the categories of the household (one column, no item is loaded),
    /// without the item that is being edited.
    /// </summary>
    private Task<List<string>> CategoriesInUseAsync(Guid? exceptItemId, CancellationToken cancellationToken)
    {
        var items = db.Items.Where(item => item.Category != "");
        if (exceptItemId is { } except)
        {
            items = items.Where(item => item.Id != except);
        }

        return items.Select(item => item.Category).Distinct().ToListAsync(cancellationToken);
    }

    /// <summary>
    /// The items that match the words and the filters. "Contains" is written with string.Contains, so
    /// EF Core escapes the %, _ and \ of the user text itself (they are never wildcards).
    /// </summary>
    private IQueryable<Item> Filtered(ItemSearchQuery query)
    {
        var items = db.Items.AsQueryable();
        foreach (var word in query.Words)
        {
            items = items.Where(item => item.NameKey.Contains(word) || item.DescriptionKey.Contains(word));
        }

        if (query.NoCategory)
        {
            items = items.Where(item => item.CategoryKey == "");
        }
        else if (query.CategoryKey is { } categoryKey)
        {
            items = items.Where(item => item.CategoryKey == categoryKey);
        }

        if (query.RoomId is { } roomId)
        {
            items = items.Where(item => item.Container!.RoomId == roomId);
        }

        if (query.Out)
        {
            items = items.Where(item => item.QuantityOut > 0);
        }

        if (query.ToComplete)
        {
            items = items.Where(item => item.HasDefaultName);
        }

        return items;
    }

    /// <summary>True for an item with every word in its name: the first group of the order (FR-11).</summary>
    private static Expression<Func<Item, bool>> AllWordsInName(IReadOnlyList<string> words)
    {
        var parameter = Expression.Parameter(typeof(Item), "item");
        Expression body = Expression.Constant(true);
        foreach (var word in words)
        {
            Expression<Func<Item, bool>> inName = item => item.NameKey.Contains(word);
            body = Expression.AndAlso(body, new ReplaceParameter(inName.Parameters[0], parameter).Visit(inName.Body));
        }

        return Expression.Lambda<Func<Item, bool>>(body, parameter);
    }

    /// <summary>503 while the search fields are being prepared (<see cref="SearchKeysBackfill"/>).</summary>
    private ObjectResult SearchNotReady()
    {
        Response.Headers.RetryAfter = "5";
        return Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "The search is being prepared. Try again in a moment.");
    }

    private Task<ItemResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Items.Where(item => item.Id == id).Select(ToResponse).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Puts one parameter in place of another, to join the bodies of several lambdas.</summary>
    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
