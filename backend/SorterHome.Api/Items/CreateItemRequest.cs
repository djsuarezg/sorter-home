namespace SorterHome.Api.Items;

/// <summary>
/// The body of POST /api/containers/{containerId}/items. A missing or null name gets the automatic
/// name ("Item N"). The quantity is required. The description and the category may be missing or
/// null (empty). The units out start at 0 and the photo is not taken (step 5.5).
/// </summary>
public sealed record CreateItemRequest(string? Name, int? Quantity, string? Description, string? Category);
