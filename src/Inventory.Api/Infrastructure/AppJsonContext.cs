using System.Text.Json;
using System.Text.Json.Serialization;
using Inventory.Api.Features.Adjusting;
using Inventory.Api.Features.Adjusting.RecordStockAdjustment;
using Inventory.Api.Features.Counting;
using Inventory.Api.Features.Counting.PostStockCount;
using Inventory.Api.Features.Counting.RecordStockCount;
using Inventory.Api.Features.Counting.StartStockCount;
using Inventory.Api.Features.Purchasing;
using Inventory.Api.Features.Purchasing.CreatePurchaseOrder;
using Inventory.Api.Features.Purchasing.ListPurchaseOrders;
using Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;
using Inventory.Api.Features.Selling;
using Inventory.Api.Features.Selling.ListSalesOrders;
using Inventory.Api.Features.Selling.PlaceSalesOrder;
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
[JsonSerializable(typeof(CreatePurchaseOrderRequest))]
[JsonSerializable(typeof(PurchaseOrderView))]
[JsonSerializable(typeof(ReceivePurchaseOrderRequest))]
[JsonSerializable(typeof(ReceivePurchaseOrderResponse))]
[JsonSerializable(typeof(Page<PurchaseOrderSummary>))]
[JsonSerializable(typeof(StartStockCountRequest))]
[JsonSerializable(typeof(RecordStockCountRequest))]
[JsonSerializable(typeof(StockCountView))]
[JsonSerializable(typeof(PostStockCountResponse))]
[JsonSerializable(typeof(Page<StockCountView>))]
[JsonSerializable(typeof(RecordStockAdjustmentRequest))]
[JsonSerializable(typeof(StockAdjustmentView))]
[JsonSerializable(typeof(Page<StockAdjustmentView>))]
[JsonSerializable(typeof(PlaceSalesOrderRequest))]
[JsonSerializable(typeof(SalesOrderView))]
[JsonSerializable(typeof(Page<SalesOrderSummary>))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
