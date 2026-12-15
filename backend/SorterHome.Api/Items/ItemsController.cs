using System.Linq.Expressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SorterHome.Api.Validation;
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
public sealed class ItemsController(SorterHomeDbContext db) : ControllerBase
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

    private Task<ItemResponse?> FindResponseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Items.Where(item => item.Id == id).Select(ToResponse).SingleOrDefaultAsync(cancellationToken);
}
