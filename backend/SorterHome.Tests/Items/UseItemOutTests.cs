using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>POST /api/items/{id}/use-out ("Used").</summary>
public sealed class UseItemOutTests(PostgresServer server) : ItemOperationTests(server, "items_use_out")
{
    protected override string Operation => "use-out";

    protected override bool FromInside => false;

    protected override (int Quantity, int QuantityOut) After(int units) => (100 - units, 20 - units);
}
