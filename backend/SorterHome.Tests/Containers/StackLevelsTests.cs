using SorterHome.Domain.Containers;

namespace SorterHome.Tests.Containers;

/// <summary>The level of a container in its stack, in the Domain alone.</summary>
public sealed class StackLevelsTests
{
    private static readonly Guid Room = Guid.CreateVersion7();

    [Fact]
    public void A_container_alone_has_no_level()
    {
        var alone = Member(0, 0, 0, 0);

        Assert.Null(StackLevels.Of([alone])[alone.Id]);
    }

    [Fact]
    public void Counts_the_levels_from_1_at_the_bottom()
    {
        var top = Member(1000, 0, 0, 1);
        var bottom = Member(1000, 0, 0, 0);

        var levels = StackLevels.Of([top, bottom]);

        Assert.Equal((1, 2), (levels[bottom.Id], levels[top.Id]));
    }

    [Fact]
    public void Closes_the_gaps_of_the_stored_stack_positions()
    {
        var bottom = Member(0, 0, 90, 0);
        var top = Member(0, 0, 90, 5);

        var levels = StackLevels.Of([bottom, top]);

        Assert.Equal((1, 2), (levels[bottom.Id], levels[top.Id]));
    }

    [Fact]
    public void Orders_by_id_when_two_have_the_same_stack_position()
    {
        // Ids of two different milliseconds, so their order is known.
        var createdAt = DateTimeOffset.UtcNow;
        var first = new StackMember(Guid.CreateVersion7(createdAt), Room, 0, 0, 0, 0);
        var second = new StackMember(Guid.CreateVersion7(createdAt.AddMilliseconds(1)), Room, 0, 0, 0, 0);

        var levels = StackLevels.Of([second, first]);

        Assert.Equal((1, 2), (levels[first.Id], levels[second.Id]));
    }

    [Fact]
    public void A_stack_needs_the_same_room_position_and_rotation()
    {
        var a = Member(0, 0, 0, 0);
        var otherRotation = Member(0, 0, 90, 1);
        var otherPlace = Member(0, 1, 0, 1);
        var otherRoom = new StackMember(Guid.CreateVersion7(), Guid.CreateVersion7(), 0, 0, 0, 1);

        var levels = StackLevels.Of([a, otherRotation, otherPlace, otherRoom]);

        Assert.All(levels.Values, Assert.Null);
    }

    private static StackMember Member(int xMm, int yMm, int rotation, int stackPosition) =>
        new(Guid.CreateVersion7(), Room, xMm, yMm, rotation, stackPosition);
}
