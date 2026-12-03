using System.Net;
using Inventory.Api.Features.Selling;
using static System.Net.HttpStatusCode;

namespace Inventory.Api.Tests.Models;

/// <summary>
/// Reference model of one <c>SalesOrder</c>. Placing, shipping and cancelling check the order first, then every line's
/// <see cref="StockModel"/>, and change all of them or none, as the API does in one transaction.
/// </summary>
public sealed class SalesOrderModel
{
    private readonly IReadOnlyList<(StockModel Stock, int Quantity)> lines;

    private SalesOrderModel(IReadOnlyList<(StockModel Stock, int Quantity)> lines) => this.lines = lines;

    public Guid Id { get; private set; }

    public string Status { get; private set; } = "open";

    /// <summary>What <c>POST /sales-orders</c> must answer; on 201 the model is returned, and the caller passes the id to <see cref="Placed"/>.</summary>
    public static (HttpStatusCode Status, SalesOrderModel? Order) Place(IReadOnlyList<(StockModel Stock, int Quantity)> lines)
    {
        if (lines.Count is 0 or > 50 || lines.Any(l => l.Quantity is < 1 or > StockModel.MaxMovement)
            || lines.Select(l => l.Stock.Sku).Distinct().Count() != lines.Count) return (BadRequest, null);
        if (!lines.All(l => l.Stock.CanReserve(l.Quantity))) return (Conflict, null);
        foreach (var (stock, quantity) in lines) stock.ReserveForOrder(quantity);
        return (Created, new SalesOrderModel(lines));
    }

    public void Placed(Guid id) => Id = id;

    public HttpStatusCode Ship()
    {
        if (Status != "open" || !lines.All(l => l.Stock.CanShip(l.Quantity))) return Conflict;
        foreach (var (stock, quantity) in lines) stock.ShipForOrder(quantity);
        Status = "shipped";
        return OK;
    }

    public HttpStatusCode Cancel()
    {
        if (Status != "open" || !lines.All(l => l.Stock.CanRelease(l.Quantity))) return Conflict;
        foreach (var (stock, quantity) in lines) stock.ReleaseForOrder(quantity);
        Status = "cancelled";
        return OK;
    }

    /// <summary>The body of <c>GET /sales-orders/{id}</c> and of the place, ship and cancel answers.</summary>
    public SalesOrderView Expected(string customer) => new(
        Id, customer, Status, lines.Sum(l => l.Quantity), lines.Select(l => new SalesOrderLineView(l.Stock.Sku, l.Quantity)).ToList());
}
