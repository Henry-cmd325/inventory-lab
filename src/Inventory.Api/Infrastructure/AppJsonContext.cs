using System.Text.Json;
using System.Text.Json.Serialization;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Features.Stock.IssueStock;
using Inventory.Api.Features.Stock.ReceiveStock;
using Inventory.Api.Features.Stock.ReleaseStock;
using Inventory.Api.Features.Stock.ReserveStock;

namespace Inventory.Api.Infrastructure;

/// <summary>Source-generated JSON for every request and response type. Add one line per new type.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ReceiveStockRequest))]
[JsonSerializable(typeof(ReceiveStockResponse))]
[JsonSerializable(typeof(IssueStockRequest))]
[JsonSerializable(typeof(IssueStockResponse))]
[JsonSerializable(typeof(ReserveStockRequest))]
[JsonSerializable(typeof(ReserveStockResponse))]
[JsonSerializable(typeof(ReleaseStockRequest))]
[JsonSerializable(typeof(ReleaseStockResponse))]
[JsonSerializable(typeof(GetStockResponse))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
