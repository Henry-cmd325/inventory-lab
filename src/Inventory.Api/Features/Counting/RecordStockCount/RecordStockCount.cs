using FastSharp.Modules;
using Inventory.Domain;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.RecordStockCount;

public sealed record RecordStockCountRequest(int? Counted);

/// <summary>Records what was found on the shelf. Recording again replaces the earlier result. Only an open count accepts it.</summary>
public sealed class RecordStockCount : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/result", Handle).WithName(nameof(RecordStockCount));

    internal static async Task<Results<Ok<StockCountView>, NotFound>> Handle(
        string id, RecordStockCountRequest request, IRecordStockCountStore store, CancellationToken ct)
    {
        var parsed = StockCountId.Parse(id);
        // A missing number must not become 0: zero is a valid count (an empty shelf).
        var counted = CountedQuantity.From(request.Counted ?? throw new DomainException("Counted quantity is required."));
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Count.Record(counted);
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(StockCountView.From(loaded.Count));
    }
}
