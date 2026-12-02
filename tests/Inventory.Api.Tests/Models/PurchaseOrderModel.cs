using System.Net;
using Inventory.Api.Features.Purchasing;
using static System.Net.HttpStatusCode;

namespace Inventory.Api.Tests.Models;

/// <summary>
/// Reference model of one <c>PurchaseOrder</c>. A receipt checks the order first, then the line's
/// <see cref="StockModel"/>, and changes both or neither, as the API does in one transaction.
/// </summary>
public sealed class PurchaseOrderModel(IReadOnlyList<StockModel> lines, IReadOnlyList<int> ordered)
{
    private readonly int[] received = new int[lines.Count];

    public string Status { get; private set; } = "open";

    /// <summary>Receive against line <paramref name="line"/>; a line number past the last one means a SKU that is not on the order.</summary>
    public HttpStatusCode Receive(int line, int quantity)
    {
        if (quantity is < 1 or > StockModel.MaxMovement || line >= lines.Count) return BadRequest;
        if (Status != "open" || quantity > ordered[line] - received[line]) return Conflict;
        var stock = lines[line].Receive(quantity);
        if (stock != OK) return stock;
        received[line] += quantity;
        if (received.SequenceEqual(ordered)) Status = "received";
        return OK;
    }

    public HttpStatusCode Cancel()
    {
        if (Status != "open") return Conflict;
        Status = "cancelled";
        return OK;
    }

    /// <summary>The lines of <c>GET /purchase-orders/{id}</c>.</summary>
    public IEnumerable<PurchaseOrderLineView> ExpectedLines =>
        lines.Select((s, i) => new PurchaseOrderLineView(s.Sku, ordered[i], received[i], ordered[i] - received[i]));
}
