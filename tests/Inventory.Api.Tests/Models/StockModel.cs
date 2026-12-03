using System.Net;
using Inventory.Api.Features.Stock.GetStock;
using static System.Net.HttpStatusCode;

namespace Inventory.Api.Tests.Models;

/// <summary>
/// Reference model of one <c>StockItem</c> as the HTTP API shows it. Shared by every model-based HTTP property that touches stock.
/// A reference model for the HTTP tests, not the domain model: it never calls <c>Inventory.Domain</c>, so a domain bug cannot hide in it too.
/// Each command returns the status the API must answer and applies the change only on success. Numbers and flags only; messages are checked elsewhere.
/// </summary>
public sealed class StockModel(string sku)
{
    /// <summary>Largest quantity one movement may move (the API's limit, a fixed number).</summary>
    public const int MaxMovement = 1_000_000;

    public string Sku { get; } = sku;

    /// <summary>False until the first successful receipt, count, found adjustment or purchase order receipt stores the SKU.</summary>
    public bool Exists { get; private set; }

    public int OnHand { get; private set; }

    public int Reserved { get; private set; }

    /// <summary>True while a count of this SKU is open. Only <see cref="StockCountModel"/> changes it.</summary>
    public bool BeingCounted { get; private set; }

    public HttpStatusCode Receive(int quantity) =>
        Move(quantity, needsItem: false, allowedWhileCounted: false, fits: true, () => OnHand += quantity);

    public HttpStatusCode Issue(int quantity) =>
        Move(quantity, needsItem: true, allowedWhileCounted: false, fits: quantity <= OnHand - Reserved, () => OnHand -= quantity);

    public HttpStatusCode Reserve(int quantity) =>
        Move(quantity, needsItem: true, allowedWhileCounted: false, fits: quantity <= OnHand - Reserved, () => Reserved += quantity);

    public HttpStatusCode Release(int quantity) =>
        Move(quantity, needsItem: true, allowedWhileCounted: true, fits: quantity <= Reserved, () => Reserved -= quantity);

    /// <summary>A stock adjustment writes units off: like an issue, but a SKU never stored is not 404, it has nothing on hand (409).</summary>
    public HttpStatusCode WriteOff(int quantity) =>
        Move(quantity, needsItem: false, allowedWhileCounted: false, fits: quantity <= OnHand - Reserved, () => OnHand -= quantity);

    /// <summary>A stock adjustment adds found units: like a receipt, it stores a SKU never seen before.</summary>
    public HttpStatusCode AddFound(int quantity) =>
        Move(quantity, needsItem: false, allowedWhileCounted: false, fits: true, () => OnHand += quantity);

    /// <summary>What <c>GET /stock/{sku}</c> must answer: 404 before the SKU exists.</summary>
    public HttpStatusCode Get() => Exists ? OK : NotFound;

    /// <summary>The body of <c>GET /stock/{sku}</c> and of the reservation answers.</summary>
    public GetStockResponse Expected => new(Sku, OnHand, Reserved, OnHand - Reserved);

    // Used by StockCountModel only: a count freezes the SKU and posting replaces on hand.
    internal void StartCount() => (Exists, BeingCounted) = (true, true);

    internal bool Covers(int counted) => counted >= Reserved;

    internal void PostCount(int counted) => (OnHand, BeingCounted) = (counted, false);

    internal void CancelCount() => BeingCounted = false;

    // Used by SalesOrderModel only. A sales order checks every line first and then changes all of them, so the checks and the
    // changes are separate. A SKU never stored has nothing available, so an order for it is 409, not 404.
    internal bool CanReserve(int quantity) => !BeingCounted && quantity <= OnHand - Reserved;

    internal bool CanShip(int quantity) => !BeingCounted && quantity <= Reserved;

    internal bool CanRelease(int quantity) => quantity <= Reserved;

    internal void ReserveForOrder(int quantity) => Reserved += quantity;

    internal void ShipForOrder(int quantity) => (OnHand, Reserved) = (OnHand - quantity, Reserved - quantity);

    internal void ReleaseForOrder(int quantity) => Reserved -= quantity;

    // The order of the checks is the API's: bad input (400), unknown SKU (404), frozen (409), not enough (409).
    private HttpStatusCode Move(int quantity, bool needsItem, bool allowedWhileCounted, bool fits, Action change)
    {
        if (quantity is < 1 or > MaxMovement) return BadRequest;
        if (needsItem && !Exists) return NotFound;
        if (BeingCounted && !allowedWhileCounted) return Conflict;
        if (!fits) return Conflict;
        change();
        Exists = true;
        return OK;
    }
}
