using System.Net;
using Inventory.Api.Features.Counting;
using static System.Net.HttpStatusCode;

namespace Inventory.Api.Tests.Models;

/// <summary>
/// Reference model of the latest <c>StockCount</c> of one SKU. Starting, posting and cancelling also change
/// the SKU's <see cref="StockModel"/>, as the API does in one transaction.
/// </summary>
public sealed class StockCountModel(StockModel stock)
{
    /// <summary>The id the API gave the latest count; null before the first successful start.</summary>
    public Guid? Id { get; private set; }

    public string Status { get; private set; } = "none";

    public int Expected { get; private set; }

    public int? Counted { get; private set; }

    private bool IsOpen => Status == "open";

    /// <summary>Start a count. On 201 the caller passes the id from the answer to <see cref="Started"/>.</summary>
    public HttpStatusCode Start() => stock.BeingCounted ? Conflict : Created;

    public void Started(Guid id)
    {
        (Id, Status, Expected, Counted) = (id, "open", stock.OnHand, null);
        stock.StartCount();
    }

    public HttpStatusCode Record(int counted)
    {
        if (counted < 0) return BadRequest;
        if (Id is null) return NotFound;
        if (!IsOpen) return Conflict;
        Counted = counted;
        return OK;
    }

    public HttpStatusCode Post()
    {
        if (Id is null) return NotFound;
        if (!IsOpen || Counted is not { } counted || !stock.Covers(counted)) return Conflict;
        Status = "posted";
        stock.PostCount(counted);
        return OK;
    }

    public HttpStatusCode Cancel()
    {
        if (Id is null) return NotFound;
        if (!IsOpen) return Conflict;
        Status = "cancelled";
        stock.CancelCount();
        return OK;
    }

    public HttpStatusCode Get() => Id is null ? NotFound : OK;

    /// <summary>The body of <c>GET /stock-counts/{id}</c>; only valid once a count started.</summary>
    public StockCountView ExpectedView => new(Id!.Value, stock.Sku, Status, Expected, Counted, Counted - Expected);
}
