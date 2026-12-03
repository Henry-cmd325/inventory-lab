using FastSharp.Modules;
using Inventory.Api.Features.Adjusting.GetStockAdjustment;
using Inventory.Api.Features.Adjusting.ListStockAdjustments;
using Inventory.Api.Features.Adjusting.RecordStockAdjustment;
using Inventory.Api.Features.Adjusting.ReverseStockAdjustment;
using Inventory.Api.Features.Counting.CancelStockCount;
using Inventory.Api.Features.Counting.GetStockCount;
using Inventory.Api.Features.Counting.ListStockCounts;
using Inventory.Api.Features.Counting.PostStockCount;
using Inventory.Api.Features.Counting.RecordStockCount;
using Inventory.Api.Features.Counting.StartStockCount;
using Inventory.Api.Features.Purchasing.CancelPurchaseOrder;
using Inventory.Api.Features.Purchasing.CreatePurchaseOrder;
using Inventory.Api.Features.Purchasing.GetPurchaseOrder;
using Inventory.Api.Features.Purchasing.ListPurchaseOrders;
using Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;
using Inventory.Api.Features.Selling.CancelSalesOrder;
using Inventory.Api.Features.Selling.GetSalesOrder;
using Inventory.Api.Features.Selling.ListSalesOrders;
using Inventory.Api.Features.Selling.PlaceSalesOrder;
using Inventory.Api.Features.Selling.ShipSalesOrder;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Features.Stock.IssueStock;
using Inventory.Api.Features.Stock.ReceiveStock;
using Inventory.Api.Features.Stock.ReleaseStock;
using Inventory.Api.Features.Stock.ReserveStock;
using Inventory.Api.Infrastructure;
using Npgsql;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

var connectionString = builder.Configuration.GetConnectionString("Inventory")
    ?? throw new InvalidOperationException("Missing connection string 'ConnectionStrings:Inventory'.");
builder.Services.AddSingleton(_ => new NpgsqlSlimDataSourceBuilder(connectionString).Build());

// One line per slice: stores. Endpoints are mapped by FastSharp from their namespaces.
builder.Services.AddSingleton<IReceiveStockStore, ReceiveStockStore>();
builder.Services.AddSingleton<IIssueStockStore, IssueStockStore>();
builder.Services.AddSingleton<IReserveStockStore, ReserveStockStore>();
builder.Services.AddSingleton<IReleaseStockStore, ReleaseStockStore>();
builder.Services.AddSingleton<IGetStockStore, GetStockStore>();
builder.Services.AddSingleton<ICreatePurchaseOrderStore, CreatePurchaseOrderStore>();
builder.Services.AddSingleton<IReceivePurchaseOrderStore, ReceivePurchaseOrderStore>();
builder.Services.AddSingleton<ICancelPurchaseOrderStore, CancelPurchaseOrderStore>();
builder.Services.AddSingleton<IGetPurchaseOrderStore, GetPurchaseOrderStore>();
builder.Services.AddSingleton<IListPurchaseOrdersStore, ListPurchaseOrdersStore>();
builder.Services.AddSingleton<IStartStockCountStore, StartStockCountStore>();
builder.Services.AddSingleton<IRecordStockCountStore, RecordStockCountStore>();
builder.Services.AddSingleton<IPostStockCountStore, PostStockCountStore>();
builder.Services.AddSingleton<ICancelStockCountStore, CancelStockCountStore>();
builder.Services.AddSingleton<IGetStockCountStore, GetStockCountStore>();
builder.Services.AddSingleton<IListStockCountsStore, ListStockCountsStore>();
builder.Services.AddSingleton<IRecordStockAdjustmentStore, RecordStockAdjustmentStore>();
builder.Services.AddSingleton<IReverseStockAdjustmentStore, ReverseStockAdjustmentStore>();
builder.Services.AddSingleton<IGetStockAdjustmentStore, GetStockAdjustmentStore>();
builder.Services.AddSingleton<IListStockAdjustmentsStore, ListStockAdjustmentsStore>();
builder.Services.AddSingleton<IPlaceSalesOrderStore, PlaceSalesOrderStore>();
builder.Services.AddSingleton<IShipSalesOrderStore, ShipSalesOrderStore>();
builder.Services.AddSingleton<ICancelSalesOrderStore, CancelSalesOrderStore>();
builder.Services.AddSingleton<IGetSalesOrderStore, GetSalesOrderStore>();
builder.Services.AddSingleton<IListSalesOrdersStore, ListSalesOrdersStore>();

var app = builder.Build();

app.UseExceptionHandler();
app.MapFastSharpEndpoints();

app.Run();

public partial class Program;
