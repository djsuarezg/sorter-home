namespace SorterHome.Api.Items;

/// <summary>
/// One result of the search (FR-11): the item and where it is. <see cref="Level"/> is the level of
/// its container in its stack, counted from 1 at the bottom with no gaps, or null when the container
/// is alone (then the location does not mention a level).
/// </summary>
public sealed record ItemSearchResult(
    ItemResponse Item,
    Guid RoomId,
    string RoomName,
    Guid ContainerId,
    string ContainerName,
    int? Level);
