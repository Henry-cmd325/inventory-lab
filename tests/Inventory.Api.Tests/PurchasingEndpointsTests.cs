using System.Net;
using System.Net.Http.Json;
using CsCheck;
using Inventory.Api.Features.Purchasing;
using Inventory.Api.Features.Purchasing.CreatePurchaseOrder;
using Inventory.Api.Features.Purchasing.ListPurchaseOrders;
using Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Tests;

// Runs one class at a time with the other tests that create purchase orders: the list tests assert totals over all orders.
[Collection(PurchaseOrderWriters.Name)]
public class PurchasingEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creating_an_order_answers_201_with_the_open_order()
    {
        var (a, b) = (ApiFactory.NewSku(), ApiFactory.NewSku());

        var response = await client.PostAsJsonAsync("/purchase-orders",
            new CreatePurchaseOrderRequest("  Acme  ", [new(a.ToLowerInvariant(), 5), new(b, 3)]), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<PurchaseOrderView>(Ct);
        Assert.NotNull(order);
        Assert.Equal($"/purchase-orders/{order.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal("Acme", order.Supplier);
        Assert.Equal("open", order.Status);
        Assert.Equal(8, order.OrderedUnits);
        Assert.Equal(0, order.ReceivedUnits);
        Assert.Equal([new(a, 5, 0, 5), new(b, 3, 0, 3)], order.Lines);
        Assert.Equivalent(order, await client.GetFromJsonAsync<PurchaseOrderView>($"/purchase-orders/{order.Id}", Ct), strict: true);
    }

    [Fact]
    public async Task Receiving_records_the_line_and_puts_units_on_hand_in_one_step()
    {
        var sku = ApiFactory.NewSku();
        var order = await Create(sku, 10);

        var first = await ReceiveAsync(order.Id, sku, 4);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = await first.Content.ReadFromJsonAsync<ReceivePurchaseOrderResponse>(Ct);
        Assert.Equal(4, body!.OnHand);
        Assert.Equal("open", body.Order.Status);
        Assert.Equal([new(sku, 10, 4, 6)], body.Order.Lines);

        var second = await (await ReceiveAsync(order.Id, sku, 6)).Content.ReadFromJsonAsync<ReceivePurchaseOrderResponse>(Ct);
        Assert.Equal("received", second!.Order.Status);
        Assert.Equal(10, second.OnHand);
        Assert.Equal(new GetStockResponse(sku, 10, 0, 10), await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct));
    }

    [Fact]
    public async Task Receiving_adds_to_stock_that_already_exists()
    {
        var sku = ApiFactory.NewSku();
        (await client.PostAsJsonAsync($"/stock/{sku}/receipts", new { quantity = 7 }, Ct)).EnsureSuccessStatusCode();
        var order = await Create(sku, 5);

        var body = await (await ReceiveAsync(order.Id, sku, 5)).Content.ReadFromJsonAsync<ReceivePurchaseOrderResponse>(Ct);

        Assert.Equal(12, body!.OnHand);
    }

    [Fact]
    public async Task Receiving_more_than_outstanding_answers_409_and_changes_nothing()
    {
        var sku = ApiFactory.NewSku();
        var order = await Create(sku, 3);
        await ReceiveAsync(order.Id, sku, 2);

        var response = await ReceiveAsync(order.Id, sku, 2);

        await AssertProblem(response, HttpStatusCode.Conflict, "More than outstanding",
            $"Cannot receive 2 of {sku} on purchase order {order.Id}: only 1 outstanding.");
        Assert.Equal(2, (await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct))!.OnHand);
        Assert.Equal(2, (await Get(order.Id))!.ReceivedUnits);
    }

    [Fact]
    public async Task Receiving_a_sku_that_is_not_on_the_order_answers_400_even_when_the_order_is_closed()
    {
        var order = await Create(ApiFactory.NewSku(), 3);
        var other = ApiFactory.NewSku();

        await AssertProblem(await ReceiveAsync(order.Id, other, 1), HttpStatusCode.BadRequest, "Business rule broken",
            $"Purchase order {order.Id} has no line for {other}.");
        (await client.PostAsync($"/purchase-orders/{order.Id}/cancellation", null, Ct)).EnsureSuccessStatusCode();
        await AssertProblem(await ReceiveAsync(order.Id, other, 1), HttpStatusCode.BadRequest, "Business rule broken",
            $"Purchase order {order.Id} has no line for {other}.");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stock/{other}", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_cancelled_order_keeps_what_arrived_and_accepts_nothing_more()
    {
        var sku = ApiFactory.NewSku();
        var order = await Create(sku, 5);
        await ReceiveAsync(order.Id, sku, 2);

        var cancel = await client.PostAsync($"/purchase-orders/{order.Id}/cancellation", null, Ct);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelled = await cancel.Content.ReadFromJsonAsync<PurchaseOrderView>(Ct);
        Assert.Equal("cancelled", cancelled!.Status);
        Assert.Equal(2, cancelled.ReceivedUnits);

        await AssertProblem(await ReceiveAsync(order.Id, sku, 1), HttpStatusCode.Conflict, "Purchase order not open",
            $"Cannot receive goods on purchase order {order.Id}: it is cancelled.");
        await AssertProblem(await client.PostAsync($"/purchase-orders/{order.Id}/cancellation", null, Ct), HttpStatusCode.Conflict,
            "Purchase order not open", $"Cannot cancel purchase order {order.Id}: it is cancelled.");
    }

    [Fact]
    public async Task Unknown_orders_answer_404()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/purchase-orders/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReceiveAsync(id, "SKU-1", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/purchase-orders/{id}/cancellation", null, Ct)).StatusCode);
    }

    [Theory]
    [InlineData("not-a-guid", "SKU-1", 1)]
    [InlineData("00000000-0000-0000-0000-000000000000", "SKU-1", 1)]
    [InlineData("RANDOM", "BAD_SKU", 1)]
    [InlineData("RANDOM", "SKU-1", 0)]
    public async Task Bad_receipts_answer_400_even_for_unknown_orders(string id, string sku, int quantity)
    {
        var target = id == "RANDOM" ? Guid.NewGuid().ToString() : id;
        var response = await client.PostAsJsonAsync($"/purchase-orders/{target}/receipts", new ReceivePurchaseOrderRequest(sku, quantity), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    public static TheoryData<string?, int, string> BadOrders => new()
    {
        { "", 1, "Supplier must have 1 to 100 characters (was 0)." },
        { new string('x', 101), 1, "Supplier must have 1 to 100 characters (was 101)." },
        { "Acme", 0, "A purchase order must have 1 to 50 lines (was 0)." },
        { "Acme", 51, "A purchase order must have 1 to 50 lines (was 51)." },
        { "Acme", -1, "SKU DUP-1 appears on more than one line." },
    };

    [Theory]
    [MemberData(nameof(BadOrders))]
    public async Task Bad_orders_answer_400_with_the_rule(string? supplier, int lines, string detail)
    {
        List<CreatePurchaseOrderLine> orderLines = lines >= 0
            ? Enumerable.Range(0, lines).Select(i => new CreatePurchaseOrderLine($"L-{i}", 1)).ToList()
            : [new("DUP-1", 1), new("dup-1", 2)];

        var response = await client.PostAsJsonAsync("/purchase-orders", new CreatePurchaseOrderRequest(supplier, orderLines), Ct);

        await AssertProblem(response, HttpStatusCode.BadRequest, "Business rule broken", detail);
    }

    [Fact]
    public async Task An_order_without_lines_in_the_body_answers_400()
    {
        var response = await client.PostAsJsonAsync("/purchase-orders", new { supplier = "Acme" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Listing_pages_through_orders_and_filters_by_status()
    {
        var sku = ApiFactory.NewSku();
        var open = await Create(sku, 1);
        var received = await Create(sku, 1);
        await ReceiveAsync(received.Id, sku, 1);

        var openIds = await AllIds("open");
        var receivedIds = await AllIds("received");
        var allIds = await AllIds(null);

        Assert.Contains(open.Id, openIds);
        Assert.DoesNotContain(received.Id, openIds);
        Assert.Contains(received.Id, receivedIds);
        Assert.Contains(open.Id, allIds);
        Assert.Contains(received.Id, allIds);
        Assert.Equal(allIds.Count, allIds.Distinct().Count());

        var page = await client.GetFromJsonAsync<Page<PurchaseOrderSummary>>("/purchase-orders?size=1&status=received", Ct);
        Assert.Single(page!.Items);
        Assert.Equal((1, 1), (page.PageNumber, page.PageSize));
        Assert.Equal(receivedIds.Count, page.TotalCount);
        var summary = (await client.GetFromJsonAsync<Page<PurchaseOrderSummary>>("/purchase-orders?size=100&status=received", Ct))!;
        Assert.All(summary.Items, s => Assert.Equal("received", s.Status));
    }

    [Fact]
    public async Task A_page_past_the_end_is_empty_and_still_counts_the_total()
    {
        var page = await client.GetFromJsonAsync<Page<PurchaseOrderSummary>>("/purchase-orders?page=100000&size=100", Ct);
        Assert.Empty(page!.Items);
        Assert.Equal(100000, page.PageNumber);
        Assert.Equal((await AllIds(null)).Count, page.TotalCount);
    }

    [Theory]
    [InlineData("status=closed", "Status must be open, received or cancelled (was 'closed').")]
    [InlineData("page=0", "Page must be 1 or more (was 0).")]
    [InlineData("size=0", "Page size must be between 1 and 100 (was 0).")]
    [InlineData("size=101", "Page size must be between 1 and 100 (was 101).")]
    public async Task Bad_list_parameters_answer_400(string query, string detail) =>
        await AssertProblem(await client.GetAsync($"/purchase-orders?{query}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);

    [Fact]
    public async Task Concurrent_receipts_never_receive_more_than_ordered()
    {
        var sku = ApiFactory.NewSku();
        var order = await Create(sku, 10);

        var responses = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => ReceiveAsync(order.Id, sku, 1)));

        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        var ok = responses.Count(r => r.StatusCode == HttpStatusCode.OK);
        Assert.InRange(ok, 1, 10);
        Assert.Equal(ok, (await Get(order.Id))!.ReceivedUnits);
        Assert.Equal(ok, (await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct))!.OnHand);
    }

    [Fact]
    public void Any_sequence_of_purchasing_requests_matches_the_model() =>
        Gen.Select(Gen.Int[1, 3], Gen.Int[1, 8].Array[3], Step.Array[1, 15]).Sample(CheckAgainstModel, iter: 30);

    private enum Command { Receive, Cancel, Get }

    /// <summary>Line index 3 means a SKU that is not on the order.</summary>
    private static readonly Gen<(Command Command, int Line, int Quantity)> Step =
        Gen.Select(Gen.Frequency((5, Gen.Const(Command.Receive)), (1, Gen.Const(Command.Cancel)), (1, Gen.Const(Command.Get))), Gen.Int[0, 3], Gen.Int[-1, 9]);

    private void CheckAgainstModel(int lineCount, int[] quantities, (Command Command, int Line, int Quantity)[] steps)
    {
        var skus = Enumerable.Range(0, lineCount).Select(_ => ApiFactory.NewSku()).ToArray();
        var stranger = ApiFactory.NewSku();
        var ordered = quantities[..lineCount];
        var received = new int[lineCount];
        var status = "open";

        var order = Create(skus.Zip(ordered).Select(x => new CreatePurchaseOrderLine(x.First, x.Second)).ToList()).GetAwaiter().GetResult();

        foreach (var (command, line, quantity) in steps)
        {
            HttpResponseMessage response;
            HttpStatusCode expected;
            switch (command)
            {
                case Command.Get:
                    response = client.GetAsync($"/purchase-orders/{order.Id}", Ct).GetAwaiter().GetResult();
                    expected = HttpStatusCode.OK;
                    break;
                case Command.Cancel:
                    response = client.PostAsync($"/purchase-orders/{order.Id}/cancellation", null, Ct).GetAwaiter().GetResult();
                    expected = status == "open" ? HttpStatusCode.OK : HttpStatusCode.Conflict;
                    if (expected == HttpStatusCode.OK) status = "cancelled";
                    break;
                default:
                    var sku = line < lineCount ? skus[line] : stranger;
                    response = ReceiveAsync(order.Id, sku, quantity).GetAwaiter().GetResult();
                    if (quantity < 1 || line >= lineCount) expected = HttpStatusCode.BadRequest;
                    else if (status != "open" || quantity > ordered[line] - received[line]) expected = HttpStatusCode.Conflict;
                    else
                    {
                        expected = HttpStatusCode.OK;
                        received[line] += quantity;
                        if (received.SequenceEqual(ordered)) status = "received";
                    }

                    break;
            }

            Assert.Equal(expected, response.StatusCode);
            var view = Get(order.Id).GetAwaiter().GetResult()!;
            Assert.Equal(status, view.Status);
            Assert.Equal(skus.Select((s, i) => new PurchaseOrderLineView(s, ordered[i], received[i], ordered[i] - received[i])), view.Lines);
            for (var i = 0; i < lineCount; i++)
            {
                var stock = client.GetAsync($"/stock/{skus[i]}", Ct).GetAwaiter().GetResult();
                if (received[i] == 0) Assert.Equal(HttpStatusCode.NotFound, stock.StatusCode);
                else Assert.Equal(received[i], stock.Content.ReadFromJsonAsync<GetStockResponse>(Ct).GetAwaiter().GetResult()!.OnHand);
            }
        }
    }

    private async Task<List<Guid>> AllIds(string? status)
    {
        var ids = new List<Guid>();
        for (var page = 1; ; page++)
        {
            var query = $"/purchase-orders?page={page}&size=100" + (status is null ? "" : $"&status={status}");
            var result = await client.GetFromJsonAsync<Page<PurchaseOrderSummary>>(query, Ct);
            ids.AddRange(result!.Items.Select(i => i.Id));
            if (result.Items.Count < 100) return ids;
        }
    }

    private Task<PurchaseOrderView> Create(string sku, int quantity) => Create([new CreatePurchaseOrderLine(sku, quantity)]);

    private async Task<PurchaseOrderView> Create(List<CreatePurchaseOrderLine> lines)
    {
        var response = await client.PostAsJsonAsync("/purchase-orders", new CreatePurchaseOrderRequest("Acme", lines), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PurchaseOrderView>(Ct))!;
    }

    private Task<HttpResponseMessage> ReceiveAsync(Guid id, string sku, int quantity) =>
        client.PostAsJsonAsync($"/purchase-orders/{id}/receipts", new ReceivePurchaseOrderRequest(sku, quantity), Ct);

    private Task<PurchaseOrderView?> Get(Guid id) => client.GetFromJsonAsync<PurchaseOrderView>($"/purchase-orders/{id}", Ct);

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string title, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.Equal(title, problem?.Title);
        Assert.Equal(detail, problem?.Detail);
    }
}
