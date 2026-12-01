using FastSharp.Modules;

namespace Inventory.Api.Health;

/// <summary>Liveness check. No group above this namespace, so it maps at the root: GET /health.</summary>
public sealed class Health : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/health", () => TypedResults.Ok("ok")).WithName(nameof(Health));
}
