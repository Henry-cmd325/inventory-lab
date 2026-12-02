namespace Inventory.Api.Tests;

/// <summary>
/// Test classes that create purchase orders. xUnit runs the classes of one collection one after another, so the
/// purchase order list tests, which compare totals over every order in the shared database, see no orders appear
/// from another class while they run (inventory run 4).
/// </summary>
[CollectionDefinition(Name)]
public sealed class PurchaseOrderWriters
{
    public const string Name = "Purchase order writers";
}
