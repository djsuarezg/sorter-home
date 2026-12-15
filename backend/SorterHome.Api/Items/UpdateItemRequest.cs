namespace SorterHome.Api.Items;

/// <summary>
/// The body of PUT /api/items/{id}: the whole item. The name and the quantity are required; a
/// missing or null description or category becomes empty. The units out change only with the
/// operations of FR-10b, an item never changes container and the photo comes in step 5.5, so
/// "quantityOut", "containerId" and "photoId" in the body are ignored like any unknown field.
/// </summary>
public sealed record UpdateItemRequest(string? Name, int? Quantity, string? Description, string? Category);
