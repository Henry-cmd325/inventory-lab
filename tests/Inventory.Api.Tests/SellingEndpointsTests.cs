using System.Net;
using System.Net.Http.Json;
using CsCheck;
using Inventory.Api.Features.Counting;
using Inventory.Api.Features.Counting.StartStockCount;
using Inventory.Api.Features.Selling;
using Inventory.Api.Features.Selling.ListSalesOrders;
using Inventory.Api.Features.Selling.PlaceSalesOrder;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Infrastructure;
using Inventory.Api.Tests.Models;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Tests;

public class SellingEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A customer no other test uses: list tests filter by it, so they never see another test's orders.</summary>
    private static string NewCustomer() => "Customer " + Guid.NewGuid().ToString("N")[..12];

    [Fact]
    public async Task Placing_an_order_reserves_every_line_and_answers_201()
    {
        var (a, b) = (ApiFactory.NewSku(), ApiFactory.NewSku());
        await Move(a, "receipts", 10);
        await Move(b, "receipts", 3);

        var response = await PlaceAsync("  Corner Shop ", (a.ToLowerInvariant(), 4), (b, 3));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = (await response.Content.ReadFromJsonAsync<SalesOrderView>(Ct))!;
        Assert.Equal($"/sales-orders/{order.Id}", response.Headers.Location?.OriginalString);
        Assert.Equivalent(new SalesOrderView(order.Id, "Corner Shop", "open", 7, [new(a, 4), new(b, 3)]), order, strict: true);
        Assert.Equivalent(order, await client.GetFromJsonAsync<SalesOrderView>($"/sales-orders/{order.Id}", Ct), strict: true);
        Assert.Equal(new GetStockResponse(a, 10, 4, 6), await Stock(a));
        Assert.Equal(new GetStockResponse(b, 3, 3, 0), await Stock(b));
    }

    [Fact]
    public async Task One_line_short_of_stock_reserves_nothing_and_answers_409()
    {
        var (a, b) = (ApiFactory.NewSku(), ApiFactory.NewSku());
        await Move(a, "receipts", 10);
        await Move(b, "receipts", 5);
        await Move(b, "reservations", 3);
        var customer = NewCustomer();

        await AssertProblem(await PlaceAsync(customer, (a, 4), (b, 3)), HttpStatusCode.Conflict, "Insufficient stock",
            $"Cannot reserve 3 of {b}: only 2 available (5 on hand, 3 reserved).");

        Assert.Equal(new GetStockResponse(a, 10, 0, 10), await Stock(a));
        Assert.Equal(new GetStockResponse(b, 5, 3, 2), await Stock(b));
        Assert.Equal(0, (await List($"customer={Uri.EscapeDataString(customer)}")).TotalCount);
    }

    [Fact]
    public async Task An_order_for_a_sku_never_stored_answers_409_not_404()
    {
        var sku = ApiFactory.NewSku();
        await AssertProblem(await PlaceAsync(NewCustomer(), (sku, 1)), HttpStatusCode.Conflict, "Insufficient stock", $"Cannot reserve 1 of {sku}: only 0 on hand.");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stock/{sku}", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_counted_sku_cannot_be_ordered()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        await StartCount(sku);
        await AssertProblem(await PlaceAsync(NewCustomer(), (sku, 1)), HttpStatusCode.Conflict, "Stock being counted",
            $"Cannot reserve {sku}: it is being counted. Post or cancel the count first.");
    }

    [Theory]
    [MemberData(nameof(BadOrders))]
    public async Task Bad_orders_answer_400_whatever_is_stored(string? customer, PlaceSalesOrderLine[]? lines, string detail)
    {
        var response = await client.PostAsJsonAsync("/sales-orders", new PlaceSalesOrderRequest(customer, lines), Ct);
        await AssertProblem(response, HttpStatusCode.BadRequest, "Business rule broken", detail);
    }

    public static TheoryData<string?, PlaceSalesOrderLine[]?, string> BadOrders => new()
    {
        { "  ", [new("UNKNOWN-1", 1)], "Customer must have 1 to 100 characters (was 0)." },
        { "Shop", null, "A sales order must have 1 to 50 lines (was 0)." },
        { "Shop", [], "A sales order must have 1 to 50 lines (was 0)." },
        { "Shop", [new("UNKNOWN-1", null)], "Quantity is required." },
        { "Shop", [new("UNKNOWN-1", 0)], "Quantity must be between 1 and 1000000 (was 0)." },
        { "Shop", [new("UNKNOWN-1", 1_000_001)], "Quantity must be between 1 and 1000000 (was 1000001)." },
        { "Shop", [new("bad sku", 1)], "SKU must have 1 to 32 characters: letters A-Z, digits or dashes." },
        { "Shop", [new("UNKNOWN-1", 1), new("unknown-1", 2)], "SKU UNKNOWN-1 appears on more than one line." },
        { "Shop", Enumerable.Range(0, 51).Select(i => new PlaceSalesOrderLine($"UNKNOWN-{i}", 1)).ToArray(), "A sales order must have 1 to 50 lines (was 51)." },
    };

    [Fact]
    public async Task Shipping_takes_the_reserved_units_off_hand()
    {
        var (a, b) = (ApiFactory.NewSku(), ApiFactory.NewSku());
        await Move(a, "receipts", 10);
        await Move(b, "receipts", 2);
        var order = await Place(NewCustomer(), (a, 4), (b, 2));

        var response = await client.PostAsync($"/sales-orders/{order.Id}/shipment", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equivalent(order with { Status = "shipped" }, await response.Content.ReadFromJsonAsync<SalesOrderView>(Ct), strict: true);
        Assert.Equal(new GetStockResponse(a, 6, 0, 6), await Stock(a));
        Assert.Equal(new GetStockResponse(b, 0, 0, 0), await Stock(b));
        await AssertProblem(await client.PostAsync($"/sales-orders/{order.Id}/shipment", null, Ct), HttpStatusCode.Conflict,
            "Sales order not open", $"Cannot ship sales order {order.Id}: it is shipped.");
        await AssertProblem(await client.PostAsync($"/sales-orders/{order.Id}/cancellation", null, Ct), HttpStatusCode.Conflict,
            "Sales order not open", $"Cannot cancel sales order {order.Id}: it is shipped.");
    }

    [Fact]
    public async Task Cancelling_releases_the_units_even_while_a_sku_is_counted()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        var order = await Place(NewCustomer(), (sku, 5));
        await StartCount(sku);

        await AssertProblem(await client.PostAsync($"/sales-orders/{order.Id}/shipment", null, Ct), HttpStatusCode.Conflict,
            "Stock being counted", $"Cannot ship {sku}: it is being counted. Post or cancel the count first.");
        var response = await client.PostAsync($"/sales-orders/{order.Id}/cancellation", null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("cancelled", (await response.Content.ReadFromJsonAsync<SalesOrderView>(Ct))!.Status);
        Assert.Equal(new GetStockResponse(sku, 5, 0, 5), await Stock(sku));
    }

    [Fact]
    public async Task Units_released_through_the_stock_endpoints_can_no_longer_be_shipped()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        var order = await Place(NewCustomer(), (sku, 4));
        await Move(sku, "releases", 2);

        await AssertProblem(await client.PostAsync($"/sales-orders/{order.Id}/shipment", null, Ct), HttpStatusCode.Conflict,
            "Not enough reserved", $"Cannot ship 4 of {sku}: only 2 reserved.");
        await AssertProblem(await client.PostAsync($"/sales-orders/{order.Id}/cancellation", null, Ct), HttpStatusCode.Conflict,
            "Not enough reserved", $"Cannot release 4 of {sku}: only 2 reserved.");

        await Move(sku, "reservations", 2);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/sales-orders/{order.Id}/shipment", null, Ct)).StatusCode);
        Assert.Equal(new GetStockResponse(sku, 1, 0, 1), await Stock(sku));
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("POST", "/shipment")]
    [InlineData("POST", "/cancellation")]
    public async Task Unknown_orders_are_404_and_malformed_ids_are_400(string method, string suffix)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), $"/sales-orders/{Guid.NewGuid()}{suffix}"), Ct)).StatusCode);
        await AssertProblem(await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), $"/sales-orders/not-a-guid{suffix}"), Ct),
            HttpStatusCode.BadRequest, "Business rule broken", "Sales order id must be a GUID (was 'not-a-guid').");
    }

    [Fact]
    public async Task The_list_filters_by_customer_and_status_and_pages()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 100);
        var customer = NewCustomer();
        var orders = new List<SalesOrderView>();
        for (var i = 1; i <= 3; i++) orders.Add(await Place(customer, (sku, i)));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/sales-orders/{orders[1].Id}/shipment", null, Ct)).StatusCode);
        var query = $"customer={Uri.EscapeDataString(" " + customer + " ")}";

        var all = await List(query);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(orders.Select((o, i) => new SalesOrderSummary(o.Id, customer, i == 1 ? "shipped" : "open", 1, i + 1)), all.Items);
        Assert.Equal([orders[1].Id], (await List(query + "&status=shipped")).Items.Select(o => o.Id));

        var second = await List(query + "&page=2&size=2");
        Assert.Equal((3L, 2, 2), (second.TotalCount, second.PageNumber, second.PageSize));
        Assert.Equal([orders[2].Id], second.Items.Select(o => o.Id));
        var past = await List(query + "&page=5&size=2");
        Assert.Equal((3L, 0), (past.TotalCount, past.Items.Count));
    }

    [Theory]
    [InlineData("status=sent", "Status must be open, shipped or cancelled (was 'sent').")]
    [InlineData("customer=%20", "Customer must have 1 to 100 characters (was 0).")]
    [InlineData("size=101", "Page size must be between 1 and 100 (was 101).")]
    [InlineData("page=0", "Page must be 1 or more (was 0).")]
    public async Task Bad_list_queries_answer_400(string query, string detail) =>
        await AssertProblem(await client.GetAsync($"/sales-orders?{query}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);

    [Fact]
    public async Task Concurrent_orders_never_reserve_more_than_on_hand()
    {
        var (a, b) = (ApiFactory.NewSku(), ApiFactory.NewSku());
        await Move(a, "receipts", 10);
        await Move(b, "receipts", 10);
        var customer = NewCustomer();

        // Half the orders name the SKUs in the other order: the store locks stock rows in SKU order, so they cannot deadlock.
        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(i =>
            i % 2 == 0 ? PlaceAsync(customer, (a, 1), (b, 1)) : PlaceAsync(customer, (b, 1), (a, 1))));

        // A lost race answers 409 "Concurrent update", like "Insufficient stock" (see vertical-slice, concurrency tests).
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var placed = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.InRange(placed, 1, 10);
        Assert.Equal(new GetStockResponse(a, 10, placed, 10 - placed), await Stock(a));
        Assert.Equal(new GetStockResponse(b, 10, placed, 10 - placed), await Stock(b));
        Assert.Equal(placed, (await List($"customer={Uri.EscapeDataString(customer)}&size=100")).TotalCount);
    }

    [Fact]
    public async Task Shipping_and_cancelling_one_order_at_once_lets_exactly_one_win()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);
        var order = await Place(NewCustomer(), (sku, 4));

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            client.PostAsync($"/sales-orders/{order.Id}/{(i % 2 == 0 ? "shipment" : "cancellation")}", null, Ct)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        var final = (await client.GetFromJsonAsync<SalesOrderView>($"/sales-orders/{order.Id}", Ct))!;
        Assert.Equal(final.Status == "shipped" ? new GetStockResponse(sku, 6, 0, 6) : new GetStockResponse(sku, 10, 0, 10), await Stock(sku));
    }

    [Fact]
    public void Selling_matches_the_reference_models_over_random_requests() =>
        Step.Array[1, 25].Sample(CheckAgainstModels, iter: 25);

    private enum Command { Receive, Reserve, Release, StartCount, CancelCount, Place, Ship, Cancel, Get }

    /// <summary>State-dependent edges: exactly what is available or reserved, and one more (see property-testing).</summary>
    private enum Pick { Random, Available, OneMoreThanAvailable, Reserved, OneMoreThanReserved }

    private static readonly Gen<(Command Command, Pick Pick, int Random, int Index)> Step = Gen.Select(
        Gen.Frequency((2, Gen.Const(Command.Receive)), (1, Gen.Const(Command.Reserve)), (1, Gen.Const(Command.Release)),
                      (1, Gen.Const(Command.StartCount)), (1, Gen.Const(Command.CancelCount)), (4, Gen.Const(Command.Place)),
                      (2, Gen.Const(Command.Ship)), (2, Gen.Const(Command.Cancel)), (1, Gen.Const(Command.Get))),
        Gen.Enum<Pick>(), Gen.Int[-1, 8], Gen.Int[0, 30]);

    private static int Resolve(Pick pick, int random, StockModel stock) => pick switch
    {
        Pick.Available => stock.OnHand - stock.Reserved,
        Pick.OneMoreThanAvailable => stock.OnHand - stock.Reserved + 1,
        Pick.Reserved => stock.Reserved,
        Pick.OneMoreThanReserved => stock.Reserved + 1,
        _ => random,
    };

    /// <summary>Two SKUs and one customer; stock, count and order commands interleave. The models are the SKUs' stock, their latest counts and the orders.</summary>
    private void CheckAgainstModels((Command Command, Pick Pick, int Random, int Index)[] steps)
    {
        var stocks = new[] { new StockModel(ApiFactory.NewSku()), new StockModel(ApiFactory.NewSku()) };
        var counts = stocks.Select(s => new StockCountModel(s)).ToArray();
        var customer = NewCustomer();
        var orders = new List<SalesOrderModel>();

        foreach (var (command, pick, random, index) in steps)
        {
            var at = index % 2;
            var stock = stocks[at];
            var quantity = Resolve(pick, random, stock);
            HttpResponseMessage response;
            HttpStatusCode expected;
            switch (command)
            {
                case Command.Receive or Command.Reserve or Command.Release:
                    var path = command switch { Command.Receive => "receipts", Command.Reserve => "reservations", _ => "releases" };
                    response = Run(MoveAsync(stock.Sku, path, quantity));
                    expected = command switch
                    {
                        Command.Receive => stock.Receive(quantity),
                        Command.Reserve => stock.Reserve(quantity),
                        _ => stock.Release(quantity),
                    };
                    break;
                case Command.StartCount:
                    response = Run(client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(stock.Sku), Ct));
                    expected = counts[at].Start();
                    if (expected == HttpStatusCode.Created) counts[at].Started(Run(response.Content.ReadFromJsonAsync<StockCountView>(Ct))!.Id);
                    break;
                case Command.CancelCount:
                    response = Run(client.PostAsync($"/stock-counts/{counts[at].Id ?? Guid.NewGuid()}/cancellation", null, Ct));
                    expected = counts[at].Cancel();
                    break;
                case Command.Place:
                    // index picks the lines: first SKU, second SKU, both, or both in the other order. Each line's quantity uses the same pick.
                    var chosen = (index % 4) switch { 0 => new[] { 0 }, 1 => [1], 2 => [0, 1], _ => [1, 0] };
                    var lines = chosen.Select((s, n) => (stocks[s], Resolve(pick, random + n, stocks[s]))).ToList();
                    response = Run(PlaceAsync(customer, lines.Select(l => (l.Item1.Sku, l.Item2)).ToArray()));
                    (expected, var placed) = SalesOrderModel.Place(lines);
                    if (placed is not null)
                    {
                        placed.Placed(Run(response.Content.ReadFromJsonAsync<SalesOrderView>(Ct))!.Id);
                        orders.Add(placed);
                    }

                    break;
                default:
                    // One more than the known orders: an unknown id.
                    var target = index % (orders.Count + 1);
                    var id = target < orders.Count ? orders[target].Id : Guid.NewGuid();
                    response = command switch
                    {
                        Command.Ship => Run(client.PostAsync($"/sales-orders/{id}/shipment", null, Ct)),
                        Command.Cancel => Run(client.PostAsync($"/sales-orders/{id}/cancellation", null, Ct)),
                        _ => Run(client.GetAsync($"/sales-orders/{id}", Ct)),
                    };
                    expected = target == orders.Count ? HttpStatusCode.NotFound
                        : command == Command.Ship ? orders[target].Ship()
                        : command == Command.Cancel ? orders[target].Cancel()
                        : HttpStatusCode.OK;
                    if (response.StatusCode == HttpStatusCode.OK && expected == HttpStatusCode.OK)
                    {
                        Assert.Equivalent(orders[target].Expected(customer), Run(response.Content.ReadFromJsonAsync<SalesOrderView>(Ct)), strict: true);
                    }

                    break;
            }

            Assert.Equal(expected, response.StatusCode);

            foreach (var s in stocks)
            {
                var stockResponse = Run(client.GetAsync($"/stock/{s.Sku}", Ct));
                Assert.Equal(s.Get(), stockResponse.StatusCode);
                if (s.Exists) Assert.Equal(s.Expected, Run(stockResponse.Content.ReadFromJsonAsync<GetStockResponse>(Ct)));
            }

            var listed = Run(client.GetFromJsonAsync<Page<SalesOrderSummary>>($"/sales-orders?customer={Uri.EscapeDataString(customer)}&size=100", Ct))!;
            Assert.Equal(orders.Select(o => (o.Id, o.Status)), listed.Items.Select(o => (o.Id, o.Status)));
        }
    }

    private static T Run<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private Task<HttpResponseMessage> PlaceAsync(string customer, params (string Sku, int Quantity)[] lines) =>
        client.PostAsJsonAsync("/sales-orders", new PlaceSalesOrderRequest(customer, lines.Select(l => new PlaceSalesOrderLine(l.Sku, l.Quantity)).ToList()), Ct);

    private async Task<SalesOrderView> Place(string customer, params (string Sku, int Quantity)[] lines)
    {
        var response = await PlaceAsync(customer, lines);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SalesOrderView>(Ct))!;
    }

    private async Task StartCount(string sku) =>
        (await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct)).EnsureSuccessStatusCode();

    private async Task<Page<SalesOrderSummary>> List(string query) =>
        (await client.GetFromJsonAsync<Page<SalesOrderSummary>>($"/sales-orders?{query}", Ct))!;

    private async Task<GetStockResponse> Stock(string sku) =>
        (await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct))!;

    private Task<HttpResponseMessage> MoveAsync(string sku, string path, int quantity) =>
        client.PostAsJsonAsync($"/stock/{sku}/{path}", new { quantity }, Ct);

    private async Task Move(string sku, string path, int quantity) => (await MoveAsync(sku, path, quantity)).EnsureSuccessStatusCode();

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string title, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.Equal(title, problem?.Title);
        Assert.Equal(detail, problem?.Detail);
    }
}
