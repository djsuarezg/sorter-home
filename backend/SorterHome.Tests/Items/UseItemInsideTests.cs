using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>POST /api/items/{id}/use-inside ("Mark as used").</summary>
public sealed class UseItemInsideTests(PostgresServer server) : ItemOperationTests(server, "items_use_inside")
{
    protected override string Operation => "use-inside";

    protected override bool FromInside => true;

    protected override (int Quantity, int QuantityOut) After(int units) => (100 - units, 20);
}
