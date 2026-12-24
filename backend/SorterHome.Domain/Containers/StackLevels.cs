namespace SorterHome.Domain.Containers;

/// <summary>
/// The level of each container in its stack, as the user sees it (FR-7): counted from 1 at the
/// bottom, with no gaps. A stack is the containers of one room with the same position and rotation.
/// The stored stack positions may have gaps (a DELETE does not renumber, step 5.4a), so the level is
/// the place of the container in its stack ordered by stack position and then by id: the same as
/// the frontend shows after its <c>normalizeStacks</c>. A container alone has no level (null).
/// </summary>
public static class StackLevels
{
    /// <summary>The level of every container of the list, by id; null for a container alone.</summary>
    public static IReadOnlyDictionary<Guid, int?> Of(IEnumerable<StackMember> containers)
    {
        var levels = new Dictionary<Guid, int?>();
        foreach (var stack in containers.GroupBy(c => (c.RoomId, c.XMm, c.YMm, c.Rotation)))
        {
            var members = stack.OrderBy(c => c.StackPosition).ThenBy(c => c.Id).ToList();
            for (var index = 0; index < members.Count; index++)
            {
                levels[members[index].Id] = members.Count > 1 ? index + 1 : null;
            }
        }

        return levels;
    }
}

/// <summary>What <see cref="StackLevels"/> needs of a container.</summary>
public sealed record StackMember(Guid Id, Guid RoomId, int XMm, int YMm, int Rotation, int StackPosition);
