namespace Inventory.Domain.Selling;

/// <summary>Where a sales order is in its life.</summary>
public enum SalesOrderStatus
{
    /// <summary>Placed: its units are reserved. It can be shipped or cancelled.</summary>
    Open = 0,

    /// <summary>Its units left the warehouse. Nothing more can happen.</summary>
    Shipped = 1,

    /// <summary>The customer cancelled it and its units were released. Nothing more can happen.</summary>
    Cancelled = 2,
}
