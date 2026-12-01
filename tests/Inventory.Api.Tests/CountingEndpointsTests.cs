using System.Net;
using System.Net.Http.Json;
using CsCheck;
using Inventory.Api.Features.Counting;
using Inventory.Api.Features.Counting.PostStockCount;
using Inventory.Api.Features.Counting.RecordStockCount;
using Inventory.Api.Features.Counting.StartStockCount;
using Inventory.Api.Features.Purchasing;
using Inventory.Api.Features.Purchasing.CreatePurchaseOrder;
using Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Tests;

// Runs one class at a time with the other tests that create purchase orders: the list tests assert totals over all orders.
[Collection(PurchaseOrderWriters.Name)]
public class CountingEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_count_freezes_the_sku_then_posting_sets_on_hand()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);
        await Move(sku, "reservations", 2);

        var start = await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct);
        Assert.Equal(HttpStatusCode.Created, start.StatusCode);
        var count = (await start.Content.ReadFromJsonAsync<StockCountView>(Ct))!;
        Assert.Equal($"/stock-counts/{count.Id}", start.Headers.Location?.OriginalString);
        Assert.Equal(new StockCountView(count.Id, sku, "open", 10, null, null), count);

        await AssertProblem(await MoveAsync(sku, "issues", 1), HttpStatusCode.Conflict, "Stock being counted",
            $"Cannot issue {sku}: it is being counted. Post or cancel the count first.");

        Assert.Equal(new StockCountView(count.Id, sku, "open", 10, 7, -3), await Record(count.Id, 7));

        var post = await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Equal(new PostStockCountResponse(new StockCountView(count.Id, sku, "posted", 10, 7, -3), 7, 2, 5),
            await post.Content.ReadFromJsonAsync<PostStockCountResponse>(Ct));
        Assert.Equal(new GetStockResponse(sku, 7, 2, 5), await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct));

        (await MoveAsync(sku, "issues", 5)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Counting_an_unknown_sku_finds_stray_units()
    {
        var sku = ApiFactory.NewSku();
        var count = await Start(sku);
        Assert.Equal(0, count.Expected);
        await Record(count.Id, 4);
        (await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(new GetStockResponse(sku, 4, 0, 4), await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct));
    }

    [Fact]
    public async Task Cancelling_keeps_on_hand_and_unfreezes()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        var count = await Start(sku);
        await Record(count.Id, 1);

        var cancel = await client.PostAsync($"/stock-counts/{count.Id}/cancellation", null, Ct);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal("cancelled", (await cancel.Content.ReadFromJsonAsync<StockCountView>(Ct))!.Status);
        Assert.Equal(5, (await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct))!.OnHand);
        await Move(sku, "issues", 5);
    }

    [Fact]
    public async Task Only_one_count_of_a_sku_runs_at_a_time()
    {
        var sku = ApiFactory.NewSku();
        await Start(sku);
        await AssertProblem(await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct), HttpStatusCode.Conflict,
            "Stock being counted", $"Cannot start a count of {sku}: it is being counted. Post or cancel the count first.");
    }

    [Fact]
    public async Task Posting_without_a_result_answers_409()
    {
        var count = await Start(ApiFactory.NewSku());
        await AssertProblem(await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct), HttpStatusCode.Conflict,
            "Count not recorded", $"Cannot post stock count {count.Id}: no counted quantity is recorded yet.");
    }

    [Fact]
    public async Task A_count_below_reserved_answers_409_and_releasing_first_lets_it_post()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);
        await Move(sku, "reservations", 6);
        var count = await Start(sku);
        await Record(count.Id, 4);

        await AssertProblem(await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct), HttpStatusCode.Conflict,
            "Count below reserved", $"Cannot post a count of 4 for {sku}: 6 are reserved. Release at least 2 first.");
        Assert.Equal("open", (await client.GetFromJsonAsync<StockCountView>($"/stock-counts/{count.Id}", Ct))!.Status);

        await Move(sku, "releases", 2);   // releases are allowed while counting
        (await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(new GetStockResponse(sku, 4, 4, 0), await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct));
    }

    [Fact]
    public async Task A_closed_count_accepts_nothing()
    {
        var count = await Start(ApiFactory.NewSku());
        (await client.PostAsync($"/stock-counts/{count.Id}/cancellation", null, Ct)).EnsureSuccessStatusCode();

        await AssertProblem(await client.PostAsJsonAsync($"/stock-counts/{count.Id}/result", new RecordStockCountRequest(1), Ct),
            HttpStatusCode.Conflict, "Stock count not open", $"Cannot record a result on stock count {count.Id}: it is cancelled.");
        await AssertProblem(await client.PostAsync($"/stock-counts/{count.Id}/posting", null, Ct),
            HttpStatusCode.Conflict, "Stock count not open", $"Cannot post stock count {count.Id}: it is cancelled.");
        await AssertProblem(await client.PostAsync($"/stock-counts/{count.Id}/cancellation", null, Ct),
            HttpStatusCode.Conflict, "Stock count not open", $"Cannot cancel stock count {count.Id}: it is cancelled.");
    }

    [Fact]
    public async Task A_purchase_order_receipt_for_a_counted_sku_answers_409_and_changes_nothing()
    {
        var sku = ApiFactory.NewSku();
        var order = await (await client.PostAsJsonAsync("/purchase-orders",
            new CreatePurchaseOrderRequest("Acme", [new CreatePurchaseOrderLine(sku, 5)]), Ct)).Content.ReadFromJsonAsync<PurchaseOrderView>(Ct);
        await Start(sku);

        var response = await client.PostAsJsonAsync($"/purchase-orders/{order!.Id}/receipts", new ReceivePurchaseOrderRequest(sku, 2), Ct);

        await AssertProblem(response, HttpStatusCode.Conflict, "Stock being counted",
            $"Cannot receive {sku}: it is being counted. Post or cancel the count first.");
        Assert.Equal(0, (await client.GetFromJsonAsync<PurchaseOrderView>($"/purchase-orders/{order.Id}", Ct))!.ReceivedUnits);
    }

    [Theory]
    [InlineData("not-a-guid", "Stock count id must be a GUID (was 'not-a-guid').")]
    [InlineData("00000000-0000-0000-0000-000000000000", "Stock count id cannot be empty.")]
    public async Task A_malformed_id_answers_400_on_every_route(string id, string detail)
    {
        await AssertProblem(await client.GetAsync($"/stock-counts/{id}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
        await AssertProblem(await client.PostAsJsonAsync($"/stock-counts/{id}/result", new RecordStockCountRequest(1), Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
        await AssertProblem(await client.PostAsync($"/stock-counts/{id}/posting", null, Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
        await AssertProblem(await client.PostAsync($"/stock-counts/{id}/cancellation", null, Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
    }

    [Fact]
    public async Task An_unknown_count_answers_404_on_every_route()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stock-counts/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/stock-counts/{id}/result", new RecordStockCountRequest(1), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/stock-counts/{id}/posting", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/stock-counts/{id}/cancellation", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Bad_input_answers_400_whatever_is_stored()
    {
        await AssertProblem(await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest("bad sku!"), Ct), HttpStatusCode.BadRequest,
            "Business rule broken", "SKU must have 1 to 32 characters: letters A-Z, digits or dashes.");
        await AssertProblem(await client.PostAsJsonAsync($"/stock-counts/{Guid.NewGuid()}/result", new RecordStockCountRequest(-1), Ct),
            HttpStatusCode.BadRequest, "Business rule broken", "Counted quantity cannot be negative (was -1).");
        await AssertProblem(await client.PostAsJsonAsync($"/stock-counts/{Guid.NewGuid()}/result", new { }, Ct),
            HttpStatusCode.BadRequest, "Business rule broken", "Counted quantity is required.");
    }

    [Fact]
    public async Task Zero_is_a_valid_count()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 3);
        var count = await Start(sku);
        Assert.Equal(new StockCountView(count.Id, sku, "open", 3, 0, -3), await Record(count.Id, 0));
    }

    [Fact]
    public async Task The_list_filters_by_status_and_sku_and_pages()
    {
        var sku = ApiFactory.NewSku();
        var first = await Start(sku);
        (await client.PostAsync($"/stock-counts/{first.Id}/cancellation", null, Ct)).EnsureSuccessStatusCode();
        var second = await Start(sku);

        var all = await client.GetFromJsonAsync<Page<StockCountView>>($"/stock-counts?sku={sku.ToLowerInvariant()}", Ct);
        Assert.Equal([first.Id, second.Id], all!.Items.Select(i => i.Id));
        Assert.Equal(2, all.TotalCount);

        var open = await client.GetFromJsonAsync<Page<StockCountView>>($"/stock-counts?sku={sku}&status=open", Ct);
        Assert.Equal([second.Id], open!.Items.Select(i => i.Id));

        var page2 = await client.GetFromJsonAsync<Page<StockCountView>>($"/stock-counts?sku={sku}&page=2&size=1", Ct);
        Assert.Equal(new Page<StockCountView>(page2!.Items, 2, 1, 2), page2);
        Assert.Equal(second.Id, Assert.Single(page2.Items).Id);

        var past = await client.GetFromJsonAsync<Page<StockCountView>>($"/stock-counts?sku={sku}&page=5&size=1", Ct);
        Assert.Empty(past!.Items);
        Assert.Equal(2, past.TotalCount);
    }

    [Theory]
    [InlineData("status=done", "Status must be open, posted or cancelled (was 'done').")]
    [InlineData("sku=bad%20sku", "SKU must have 1 to 32 characters: letters A-Z, digits or dashes.")]
    [InlineData("page=0", "Page must be 1 or more (was 0).")]
    [InlineData("size=101", "Page size must be between 1 and 100 (was 101).")]
    public async Task Bad_list_parameters_answer_400(string query, string detail) =>
        await AssertProblem(await client.GetAsync($"/stock-counts?{query}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);

    [Fact]
    public async Task Parallel_starts_on_one_sku_open_exactly_one_count()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 3);
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var open = await client.GetFromJsonAsync<Page<StockCountView>>($"/stock-counts?sku={sku}&status=open", Ct);
        Assert.Equal(1, open!.TotalCount);
    }

    [Fact]
    public async Task Issues_racing_a_count_never_change_stock_after_it_started()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 100);
        var issues = Enumerable.Range(0, 20).Select(_ => MoveAsync(sku, "issues", 1)).ToList();
        var start = client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct);
        var all = await Task.WhenAll(issues.Append(start));

        // The start may lose the race to an issue (version changed: 409); then it is retried, like a client would.
        var started = await start;
        while (started.StatusCode == HttpStatusCode.Conflict)
        {
            started = await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct);
        }

        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        var count = (await started.Content.ReadFromJsonAsync<StockCountView>(Ct))!;
        var issued = all[..20].Count(r => r.IsSuccessStatusCode);
        Assert.All(all[..20], r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(100 - issued, (await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct))!.OnHand);
        Assert.Equal(100 - issued, count.Expected);
    }

    [Fact]
    public void Counting_matches_a_simple_model_over_random_requests() =>
        Step.Array[1, 25].Sample(CheckAgainstModel, iter: 25);

    private enum Command { Receive, Issue, Reserve, Release, Start, Record, Post, Cancel, GetCount }

    private static readonly Gen<(Command Command, int Quantity)> Step = Gen.Select(Gen.Enum<Command>(), Gen.Int[-1, 12]);

    /// <summary>One SKU; stock commands and count commands interleave. The model is on hand, reserved and the current count.</summary>
    private void CheckAgainstModel((Command Command, int Quantity)[] steps)
    {
        var sku = ApiFactory.NewSku();
        int onHand = 0, reserved = 0;
        var exists = false;
        Guid? countId = null;          // the latest count, open or closed
        var countStatus = "none";
        int expectedOnHand = 0;
        int? counted = null;

        foreach (var (command, quantity) in steps)
        {
            HttpResponseMessage response;
            HttpStatusCode expected;
            var open = countStatus == "open";
            switch (command)
            {
                case Command.Receive or Command.Issue or Command.Reserve or Command.Release:
                    var path = command switch { Command.Receive => "receipts", Command.Issue => "issues", Command.Reserve => "reservations", _ => "releases" };
                    response = MoveAsync(sku, path, quantity).GetAwaiter().GetResult();
                    if (quantity < 1) expected = HttpStatusCode.BadRequest;
                    else if (command != Command.Receive && !exists) expected = HttpStatusCode.NotFound;
                    else if (command != Command.Release && open) expected = HttpStatusCode.Conflict;
                    else if (command is Command.Issue or Command.Reserve && quantity > onHand - reserved) expected = HttpStatusCode.Conflict;
                    else if (command == Command.Release && quantity > reserved) expected = HttpStatusCode.Conflict;
                    else expected = HttpStatusCode.OK;

                    if (expected == HttpStatusCode.OK)
                    {
                        exists = true;
                        switch (command)
                        {
                            case Command.Receive: onHand += quantity; break;
                            case Command.Issue: onHand -= quantity; break;
                            case Command.Reserve: reserved += quantity; break;
                            case Command.Release: reserved -= quantity; break;
                        }
                    }

                    break;
                case Command.Start:
                    response = client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct).GetAwaiter().GetResult();
                    expected = open ? HttpStatusCode.Conflict : HttpStatusCode.Created;
                    if (!open)
                    {
                        exists = true;
                        countId = response.Content.ReadFromJsonAsync<StockCountView>(Ct).GetAwaiter().GetResult()!.Id;
                        (countStatus, expectedOnHand, counted) = ("open", onHand, null);
                    }

                    break;
                case Command.Record:
                    response = client.PostAsJsonAsync($"/stock-counts/{countId ?? Guid.NewGuid()}/result", new RecordStockCountRequest(quantity), Ct).GetAwaiter().GetResult();
                    expected = quantity < 0 ? HttpStatusCode.BadRequest : countId is null ? HttpStatusCode.NotFound : open ? HttpStatusCode.OK : HttpStatusCode.Conflict;
                    if (expected == HttpStatusCode.OK) counted = quantity;
                    break;
                case Command.Post:
                    response = client.PostAsync($"/stock-counts/{countId ?? Guid.NewGuid()}/posting", null, Ct).GetAwaiter().GetResult();
                    expected = countId is null ? HttpStatusCode.NotFound
                        : !open || counted is null || counted < reserved ? HttpStatusCode.Conflict
                        : HttpStatusCode.OK;
                    if (expected == HttpStatusCode.OK) (countStatus, onHand) = ("posted", counted!.Value);
                    break;
                case Command.Cancel:
                    response = client.PostAsync($"/stock-counts/{countId ?? Guid.NewGuid()}/cancellation", null, Ct).GetAwaiter().GetResult();
                    expected = countId is null ? HttpStatusCode.NotFound : open ? HttpStatusCode.OK : HttpStatusCode.Conflict;
                    if (expected == HttpStatusCode.OK) countStatus = "cancelled";
                    break;
                default:
                    response = client.GetAsync($"/stock-counts/{countId ?? Guid.NewGuid()}", Ct).GetAwaiter().GetResult();
                    expected = countId is null ? HttpStatusCode.NotFound : HttpStatusCode.OK;
                    break;
            }

            Assert.Equal(expected, response.StatusCode);

            var stock = client.GetAsync($"/stock/{sku}", Ct).GetAwaiter().GetResult();
            if (!exists) Assert.Equal(HttpStatusCode.NotFound, stock.StatusCode);
            else Assert.Equal(new GetStockResponse(sku, onHand, reserved, onHand - reserved),
                stock.Content.ReadFromJsonAsync<GetStockResponse>(Ct).GetAwaiter().GetResult());

            if (countId is { } id)
            {
                Assert.Equal(new StockCountView(id, sku, countStatus, expectedOnHand, counted, counted - expectedOnHand),
                    client.GetFromJsonAsync<StockCountView>($"/stock-counts/{id}", Ct).GetAwaiter().GetResult());
            }
        }
    }

    private async Task<StockCountView> Start(string sku)
    {
        var response = await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<StockCountView>(Ct))!;
    }

    private async Task<StockCountView> Record(Guid id, int counted)
    {
        var response = await client.PostAsJsonAsync($"/stock-counts/{id}/result", new RecordStockCountRequest(counted), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<StockCountView>(Ct))!;
    }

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
