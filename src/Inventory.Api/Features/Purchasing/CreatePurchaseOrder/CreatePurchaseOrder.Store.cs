using Inventory.Domain.Purchasing;
using Npgsql;

namespace Inventory.Api.Features.Purchasing.CreatePurchaseOrder;

public interface ICreatePurchaseOrderStore
{
    Task InsertAsync(PurchaseOrder order, CancellationToken ct);
}

public sealed class CreatePurchaseOrderStore(NpgsqlDataSource db) : ICreatePurchaseOrderStore
{
    public async Task InsertAsync(PurchaseOrder order, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var insert = new NpgsqlCommand("INSERT INTO purchase_orders (id, supplier, status, version) VALUES ($1, $2, $3, 1)", connection, tx))
        {
            insert.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = order.Supplier.Name });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = PurchaseOrderStatusText.Of(order.Status) });
            await insert.ExecuteNonQueryAsync(ct);
        }

        var batch = new NpgsqlBatch(connection, tx);
        await using (batch)
        {
            for (var i = 0; i < order.Lines.Count; i++)
            {
                var line = order.Lines[i];
                var command = new NpgsqlBatchCommand("INSERT INTO purchase_order_lines (order_id, line_no, sku, ordered, received) VALUES ($1, $2, $3, $4, $5)");
                command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
                command.Parameters.Add(new NpgsqlParameter<short> { TypedValue = (short)(i + 1) });
                command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = line.Sku.Value });
                command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = line.Ordered });
                command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = line.Received });
                batch.BatchCommands.Add(command);
            }

            await batch.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}
