using SorterHome.Tests.Database;

namespace SorterHome.Tests.Items;

/// <summary>POST /api/items/{id}/put-back.</summary>
public sealed class PutBackItemTests(PostgresServer server) : ItemOperationTests(server, "items_put_back")
{
    protected override string Operation => "put-back";

    protected override bool FromInside => false;

    protected override (int Quantity, int QuantityOut) After(int units) => (100, 20 - units);
}
