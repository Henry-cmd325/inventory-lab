using Inventory.Domain.Selling;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Selling.GetSalesOrder;

public interface IGetSalesOrderStore
{
    Task<SalesOrder?> FindAsync(SalesOrderId id, CancellationToken ct);
}

/// <summary>Read only: no row version, because nothing is written.</summary>
public sealed class GetSalesOrderStore(NpgsqlDataSource db) : IGetSalesOrderStore
{
    public async Task<SalesOrder?> FindAsync(SalesOrderId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT o.customer, o.status, l.sku, l.quantity
            FROM sales_orders o JOIN sales_order_lines l ON l.order_id = o.id
            WHERE o.id = $1 ORDER BY l.line_no
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? customer = null, status = null;
        var lines = new List<(Sku, int)>();
        while (await reader.ReadAsync(ct))
        {
            customer = reader.GetString(0);
            status = reader.GetString(1);
            lines.Add((Sku.Parse(reader.GetString(2)), reader.GetInt32(3)));
        }

        return customer is null
            ? null
            : SalesOrder.Restore(id, Customer.Parse(customer), SalesOrderStatusText.Parse(status) ?? (SalesOrderStatus)(-1), lines);
    }
}
