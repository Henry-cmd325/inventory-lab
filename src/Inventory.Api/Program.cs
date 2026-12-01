using FastSharp.Modules;
using Inventory.Api.Features.Purchasing.CancelPurchaseOrder;
using Inventory.Api.Features.Purchasing.CreatePurchaseOrder;
using Inventory.Api.Features.Purchasing.GetPurchaseOrder;
using Inventory.Api.Features.Purchasing.ListPurchaseOrders;
using Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;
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

var app = builder.Build();

app.UseExceptionHandler();
// Name the assembly: with no argument FastSharp maps the entry assembly, which is the test host under WebApplicationFactory.
app.MapFastSharpEndpoints(typeof(Program).Assembly);

app.Run();

public partial class Program;
