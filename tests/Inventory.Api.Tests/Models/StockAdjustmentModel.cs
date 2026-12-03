using System.Net;
using Inventory.Api.Features.Adjusting;
using static System.Net.HttpStatusCode;

namespace Inventory.Api.Tests.Models;

/// <summary>
/// Reference model of the stock adjustments of one SKU. Recording and reversing also change the SKU's <see cref="StockModel"/>,
/// as the API does in one transaction. Never calls <c>Inventory.Domain</c>.
/// </summary>
public sealed class StockAdjustmentModel(StockModel stock)
{
    public const int MaxNote = 200;

    private static readonly string[] Reasons = ["damaged", "expired", "lost", "found"];

    private readonly List<StockAdjustmentView> adjustments = [];

    /// <summary>Every adjustment the API accepted, oldest first: what <c>GET /stock-adjustments?sku=</c> must list.</summary>
    public IReadOnlyList<StockAdjustmentView> All => adjustments;

    /// <summary>Record an adjustment. On 201 the caller passes the id from the answer to <see cref="Recorded"/>.</summary>
    public HttpStatusCode Record(string reason, int quantity, string? note)
    {
        if (!Reasons.Contains(reason) || quantity is < 1 or > StockModel.MaxMovement || note?.Trim().Length > MaxNote) return BadRequest;
        var status = reason == "found" ? stock.AddFound(quantity) : stock.WriteOff(quantity);
        return status == OK ? Created : status;
    }

    public void Recorded(Guid id, string reason, int quantity, string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        adjustments.Add(new StockAdjustmentView(id, stock.Sku, reason, quantity, reason == "found" ? quantity : -quantity, trimmed, "applied"));
    }

    /// <summary>Reverse the adjustment at <paramref name="index"/>; an index past the end stands for an id the API never gave (404).</summary>
    public HttpStatusCode Reverse(int index)
    {
        if (index >= adjustments.Count) return NotFound;
        var adjustment = adjustments[index];
        if (adjustment.Status == "reversed") return Conflict;
        var status = adjustment.Change > 0 ? stock.WriteOff(adjustment.Quantity) : stock.AddFound(adjustment.Quantity);
        if (status == OK) adjustments[index] = adjustment with { Status = "reversed" };
        return status;
    }
}
