namespace SorterHome.Api.Items;

/// <summary>
/// An item as the API returns it. The quantity is the total; the units inside are
/// <c>quantity - quantityOut</c>. The photo id is null until photos exist on the server (step 5.5).
/// The stored order is the order of the lists, not a field.
/// </summary>
public sealed record ItemResponse(
    Guid Id,
    Guid ContainerId,
    string Name,
    int Quantity,
    int QuantityOut,
    string Description,
    string Category,
    Guid? PhotoId);
