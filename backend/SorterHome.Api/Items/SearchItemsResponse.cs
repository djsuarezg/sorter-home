namespace SorterHome.Api.Items;

/// <summary>
/// The answer of GET /api/items: the total number of items that match (for "Showing 50 of 312
/// results") and the results of the page that was asked for, in the order of FR-11.
/// </summary>
public sealed record SearchItemsResponse(int Total, IReadOnlyList<ItemSearchResult> Results);
