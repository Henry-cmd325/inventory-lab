using Inventory.Domain.Stock;

namespace Inventory.Domain.Selling;

/// <summary>One SKU on a sales order and how many units the customer ordered. Lines never change after the order is placed.</summary>
public sealed record SalesOrderLine(Sku Sku, Quantity Quantity);
