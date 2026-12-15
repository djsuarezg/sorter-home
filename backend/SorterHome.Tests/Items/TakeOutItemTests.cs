using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>POST /api/items/{id}/take-out.</summary>
public sealed class TakeOutItemTests(PostgresServer server) : ItemOperationTests(server, "items_take_out")
{
    protected override string Operation => "take-out";

    protected override bool FromInside => true;

    protected override (int Quantity, int QuantityOut) After(int units) => (100, 20 + units);
}
