using System.Net;
using System.Net.Http.Json;
using CsCheck;
using Inventory.Api.Features.Adjusting;
using Inventory.Api.Features.Adjusting.RecordStockAdjustment;
using Inventory.Api.Features.Counting;
using Inventory.Api.Features.Counting.StartStockCount;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Infrastructure;
using Inventory.Api.Tests.Models;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Tests;

public class AdjustingEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_write_off_takes_units_off_hand_and_is_recorded()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);

        var response = await client.PostAsJsonAsync("/stock-adjustments", new RecordStockAdjustmentRequest(sku, "damaged", 3, "  forklift hit pallet 7 "), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var adjustment = (await response.Content.ReadFromJsonAsync<StockAdjustmentView>(Ct))!;
        Assert.Equal($"/stock-adjustments/{adjustment.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(new StockAdjustmentView(adjustment.Id, sku, "damaged", 3, -3, "forklift hit pallet 7", "applied"), adjustment);
        Assert.Equal(adjustment, await client.GetFromJsonAsync<StockAdjustmentView>($"/stock-adjustments/{adjustment.Id}", Ct));
        Assert.Equal(new GetStockResponse(sku, 7, 0, 7), await Stock(sku));
    }

    [Fact]
    public async Task Found_units_on_an_unknown_sku_create_its_stock()
    {
        var sku = ApiFactory.NewSku();
        var adjustment = await Record(sku, "FOUND", 4, "   ");
        Assert.Equal(new StockAdjustmentView(adjustment.Id, sku, "found", 4, 4, null, "applied"), adjustment);
        Assert.Equal(new GetStockResponse(sku, 4, 0, 4), await Stock(sku));
    }

    [Fact]
    public async Task A_write_off_on_an_unknown_sku_answers_409_and_stores_nothing()
    {
        var sku = ApiFactory.NewSku();
        await AssertProblem(await RecordAsync(sku, "lost", 1), HttpStatusCode.Conflict, "Insufficient stock", $"Cannot write off 1 of {sku}: only 0 on hand.");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stock/{sku}", Ct)).StatusCode);
        Assert.Equal(0, (await List($"sku={sku}")).TotalCount);
    }

    [Fact]
    public async Task Only_available_stock_can_be_written_off()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);
        await Move(sku, "reservations", 4);

        await AssertProblem(await RecordAsync(sku, "expired", 7), HttpStatusCode.Conflict, "Insufficient stock",
            $"Cannot write off 7 of {sku}: only 6 available (10 on hand, 4 reserved).");
        await Record(sku, "expired", 6);
        Assert.Equal(new GetStockResponse(sku, 4, 4, 0), await Stock(sku));
    }

    [Fact]
    public async Task Reversing_a_write_off_puts_the_units_back_once()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        var adjustment = await Record(sku, "lost", 5);

        var reverse = await client.PostAsync($"/stock-adjustments/{adjustment.Id}/reversal", null, Ct);

        Assert.Equal(HttpStatusCode.OK, reverse.StatusCode);
        Assert.Equal(adjustment with { Status = "reversed" }, await reverse.Content.ReadFromJsonAsync<StockAdjustmentView>(Ct));
        Assert.Equal(new GetStockResponse(sku, 5, 0, 5), await Stock(sku));
        await AssertProblem(await client.PostAsync($"/stock-adjustments/{adjustment.Id}/reversal", null, Ct), HttpStatusCode.Conflict,
            "Adjustment already reversed", $"Cannot reverse stock adjustment {adjustment.Id}: it is already reversed.");
        Assert.Equal(5, (await Stock(sku)).OnHand);
    }

    [Fact]
    public async Task Taking_found_units_back_needs_them_available()
    {
        var sku = ApiFactory.NewSku();
        var found = await Record(sku, "found", 3);
        await Move(sku, "reservations", 1);

        await AssertProblem(await client.PostAsync($"/stock-adjustments/{found.Id}/reversal", null, Ct), HttpStatusCode.Conflict,
            "Insufficient stock", $"Cannot reverse an adjustment of 3 of {sku}: only 2 available (3 on hand, 1 reserved).");
        Assert.Equal("applied", (await client.GetFromJsonAsync<StockAdjustmentView>($"/stock-adjustments/{found.Id}", Ct))!.Status);

        await Move(sku, "releases", 1);
        (await client.PostAsync($"/stock-adjustments/{found.Id}/reversal", null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(new GetStockResponse(sku, 0, 0, 0), await Stock(sku));
    }

    [Fact]
    public async Task Nothing_is_adjusted_or_reversed_while_the_sku_is_counted()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 5);
        var adjustment = await Record(sku, "damaged", 1);
        (await client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct)).EnsureSuccessStatusCode();

        await AssertProblem(await RecordAsync(sku, "found", 1), HttpStatusCode.Conflict, "Stock being counted",
            $"Cannot add found units to {sku}: it is being counted. Post or cancel the count first.");
        await AssertProblem(await RecordAsync(sku, "damaged", 1), HttpStatusCode.Conflict, "Stock being counted",
            $"Cannot write off {sku}: it is being counted. Post or cancel the count first.");
        await AssertProblem(await client.PostAsync($"/stock-adjustments/{adjustment.Id}/reversal", null, Ct), HttpStatusCode.Conflict,
            "Stock being counted", $"Cannot reverse an adjustment of {sku}: it is being counted. Post or cancel the count first.");
        Assert.Equal(4, (await Stock(sku)).OnHand);
    }

    [Theory]
    [InlineData("bad sku!", "lost", 1, null, "SKU must have 1 to 32 characters: letters A-Z, digits or dashes.")]
    [InlineData(null, "lost", 1, null, "SKU must have 1 to 32 characters: letters A-Z, digits or dashes.")]
    [InlineData("T-UNKNOWN-1", "stolen", 1, null, "Reason must be damaged, expired, lost or found (was 'stolen').")]
    [InlineData("T-UNKNOWN-1", null, 1, null, "Reason must be damaged, expired, lost or found (was '').")]
    [InlineData("T-UNKNOWN-1", "lost", 0, null, "Quantity must be between 1 and 1000000 (was 0).")]
    [InlineData("T-UNKNOWN-1", "found", 1_000_001, null, "Quantity must be between 1 and 1000000 (was 1000001).")]
    public async Task Bad_input_answers_400_whatever_is_stored(string? sku, string? reason, int quantity, string? note, string detail) =>
        await AssertProblem(await client.PostAsJsonAsync("/stock-adjustments", new RecordStockAdjustmentRequest(sku, reason, quantity, note), Ct),
            HttpStatusCode.BadRequest, "Business rule broken", detail);

    [Fact]
    public async Task A_note_longer_than_200_characters_answers_400()
    {
        await AssertProblem(await client.PostAsJsonAsync("/stock-adjustments", new RecordStockAdjustmentRequest("T-UNKNOWN-1", "lost", 1, new string('x', 201)), Ct),
            HttpStatusCode.BadRequest, "Business rule broken", "Note must have at most 200 characters (was 201).");
        var sku = ApiFactory.NewSku();
        Assert.Equal(200, (await Record(sku, "found", 1, new string('x', 200))).Note!.Length);
    }

    [Theory]
    [InlineData("not-a-guid", "Stock adjustment id must be a GUID (was 'not-a-guid').")]
    [InlineData("00000000-0000-0000-0000-000000000000", "Stock adjustment id cannot be empty.")]
    public async Task A_malformed_id_answers_400_on_every_route(string id, string detail)
    {
        await AssertProblem(await client.GetAsync($"/stock-adjustments/{id}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
        await AssertProblem(await client.PostAsync($"/stock-adjustments/{id}/reversal", null, Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);
    }

    [Fact]
    public async Task An_unknown_adjustment_answers_404_on_every_route()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/stock-adjustments/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/stock-adjustments/{id}/reversal", null, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_list_filters_by_sku_reason_and_status_and_pages()
    {
        var sku = ApiFactory.NewSku();
        var found = await Record(sku, "found", 10);
        var damaged = await Record(sku, "damaged", 2);
        var lost = await Record(sku, "lost", 1);
        (await client.PostAsync($"/stock-adjustments/{damaged.Id}/reversal", null, Ct)).EnsureSuccessStatusCode();

        var all = await List($"sku={sku.ToLowerInvariant()}");
        Assert.Equal([found.Id, damaged.Id, lost.Id], all.Items.Select(i => i.Id));
        Assert.Equal([10, -2, -1], all.Items.Select(i => i.Change));
        Assert.Equal(3, all.TotalCount);

        Assert.Equal([lost.Id], (await List($"sku={sku}&reason=Lost")).Items.Select(i => i.Id));
        Assert.Equal([damaged.Id], (await List($"sku={sku}&status=reversed")).Items.Select(i => i.Id));
        Assert.Equal([found.Id, lost.Id], (await List($"sku={sku}&status=applied")).Items.Select(i => i.Id));

        var page2 = await List($"sku={sku}&page=2&size=2");
        Assert.Equal(new Page<StockAdjustmentView>(page2.Items, 2, 2, 3), page2);
        Assert.Equal(lost.Id, Assert.Single(page2.Items).Id);

        var past = await List($"sku={sku}&page=9&size=2");
        Assert.Empty(past.Items);
        Assert.Equal(3, past.TotalCount);
    }

    [Theory]
    [InlineData("status=done", "Status must be applied or reversed (was 'done').")]
    [InlineData("reason=stolen", "Reason must be damaged, expired, lost or found (was 'stolen').")]
    [InlineData("sku=bad%20sku", "SKU must have 1 to 32 characters: letters A-Z, digits or dashes.")]
    [InlineData("page=0", "Page must be 1 or more (was 0).")]
    [InlineData("size=101", "Page size must be between 1 and 100 (was 101).")]
    public async Task Bad_list_parameters_answer_400(string query, string detail) =>
        await AssertProblem(await client.GetAsync($"/stock-adjustments?{query}", Ct), HttpStatusCode.BadRequest, "Business rule broken", detail);

    [Fact]
    public async Task Parallel_write_offs_never_take_more_than_was_on_hand()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);

        var responses = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => RecordAsync(sku, "lost", 1)));

        // 409 is either "Insufficient stock" or a lost race ("Concurrent update"); both leave the stock unchanged.
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var written = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.InRange(written, 1, 10);
        Assert.Equal(10 - written, (await Stock(sku)).OnHand);
        Assert.Equal(written, (await List($"sku={sku}")).TotalCount);
    }

    [Fact]
    public async Task Parallel_reversals_of_one_adjustment_reverse_it_once()
    {
        var sku = ApiFactory.NewSku();
        await Move(sku, "receipts", 10);
        var adjustment = await Record(sku, "damaged", 4);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            client.PostAsync($"/stock-adjustments/{adjustment.Id}/reversal", null, Ct)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(10, (await Stock(sku)).OnHand);
    }

    [Fact]
    public void Adjusting_matches_the_reference_models_over_random_requests() =>
        Step.Array[1, 25].Sample(CheckAgainstModels, iter: 25);

    private enum Command { Receive, Issue, Reserve, Release, StartCount, CancelCount, WriteOff, Found, Reverse, GetAdjustment }

    /// <summary>
    /// How to pick a quantity. Random numbers rarely land on "exactly what is available" or "exactly what is reserved", so the
    /// generator asks for those state-dependent edges on purpose; the models turn them into numbers when the step runs.
    /// </summary>
    private enum Pick { Random, Available, OneMoreThanAvailable, Reserved, OneMoreThanReserved }

    private static readonly string[] WriteOffReasons = ["damaged", "expired", "lost"];

    private static readonly Gen<(Command Command, Pick Pick, int Random, int Index)> Step =
        Gen.Select(Gen.Enum<Command>(), Gen.Enum<Pick>(), Gen.Int[-1, 12], Gen.Int[0, 30]);

    private static int Resolve(Pick pick, int random, StockModel stock) => pick switch
    {
        Pick.Available => stock.OnHand - stock.Reserved,
        Pick.OneMoreThanAvailable => stock.OnHand - stock.Reserved + 1,
        Pick.Reserved => stock.Reserved,
        Pick.OneMoreThanReserved => stock.Reserved + 1,
        _ => random,
    };

    /// <summary>One SKU; stock, count and adjustment commands interleave. The models are the SKU's stock, its latest count and its adjustments.</summary>
    private void CheckAgainstModels((Command Command, Pick Pick, int Random, int Index)[] steps)
    {
        var sku = ApiFactory.NewSku();
        var stock = new StockModel(sku);
        var count = new StockCountModel(stock);
        var adjustments = new StockAdjustmentModel(stock);
        var ids = new List<Guid>();

        foreach (var (command, pick, random, index) in steps)
        {
            var quantity = Resolve(pick, random, stock);
            HttpResponseMessage response;
            HttpStatusCode expected;
            switch (command)
            {
                case Command.Receive or Command.Issue or Command.Reserve or Command.Release:
                    var path = command switch { Command.Receive => "receipts", Command.Issue => "issues", Command.Reserve => "reservations", _ => "releases" };
                    response = Run(MoveAsync(sku, path, quantity));
                    expected = command switch
                    {
                        Command.Receive => stock.Receive(quantity),
                        Command.Issue => stock.Issue(quantity),
                        Command.Reserve => stock.Reserve(quantity),
                        _ => stock.Release(quantity),
                    };
                    break;
                case Command.StartCount:
                    response = Run(client.PostAsJsonAsync("/stock-counts", new StartStockCountRequest(sku), Ct));
                    expected = count.Start();
                    if (expected == HttpStatusCode.Created) count.Started(Run(response.Content.ReadFromJsonAsync<StockCountView>(Ct))!.Id);
                    break;
                case Command.CancelCount:
                    response = Run(client.PostAsync($"/stock-counts/{count.Id ?? Guid.NewGuid()}/cancellation", null, Ct));
                    expected = count.Cancel();
                    break;
                case Command.WriteOff or Command.Found:
                    var reason = command == Command.Found ? "found" : WriteOffReasons[index % 3];
                    var note = index % 4 == 0 ? null : $" note {index} ";
                    response = Run(client.PostAsJsonAsync("/stock-adjustments", new RecordStockAdjustmentRequest(sku, reason, quantity, note), Ct));
                    expected = adjustments.Record(reason, quantity, note);
                    if (expected == HttpStatusCode.Created)
                    {
                        var id = Run(response.Content.ReadFromJsonAsync<StockAdjustmentView>(Ct))!.Id;
                        ids.Add(id);
                        adjustments.Recorded(id, reason, quantity, note);
                    }

                    break;
                case Command.Reverse:
                    var target = index % (ids.Count + 1);   // one more than the known ids: an unknown id
                    response = Run(client.PostAsync($"/stock-adjustments/{(target < ids.Count ? ids[target] : Guid.NewGuid())}/reversal", null, Ct));
                    expected = adjustments.Reverse(target);
                    break;
                default:
                    var get = index % (ids.Count + 1);
                    response = Run(client.GetAsync($"/stock-adjustments/{(get < ids.Count ? ids[get] : Guid.NewGuid())}", Ct));
                    expected = get < ids.Count ? HttpStatusCode.OK : HttpStatusCode.NotFound;
                    if (expected == HttpStatusCode.OK) Assert.Equal(adjustments.All[get], Run(response.Content.ReadFromJsonAsync<StockAdjustmentView>(Ct)));
                    break;
            }

            Assert.Equal(expected, response.StatusCode);

            var stockResponse = Run(client.GetAsync($"/stock/{sku}", Ct));
            Assert.Equal(stock.Get(), stockResponse.StatusCode);
            if (stock.Exists) Assert.Equal(stock.Expected, Run(stockResponse.Content.ReadFromJsonAsync<GetStockResponse>(Ct)));

            var listed = Run(client.GetFromJsonAsync<Page<StockAdjustmentView>>($"/stock-adjustments?sku={sku}&size=100", Ct))!;
            Assert.Equal(adjustments.All, listed.Items);
        }
    }

    private static T Run<T>(Task<T> task) => task.GetAwaiter().GetResult();

    private Task<HttpResponseMessage> RecordAsync(string sku, string reason, int quantity, string? note = null) =>
        client.PostAsJsonAsync("/stock-adjustments", new RecordStockAdjustmentRequest(sku, reason, quantity, note), Ct);

    private async Task<StockAdjustmentView> Record(string sku, string reason, int quantity, string? note = null)
    {
        var response = await RecordAsync(sku, reason, quantity, note);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StockAdjustmentView>(Ct))!;
    }

    private async Task<Page<StockAdjustmentView>> List(string query) =>
        (await client.GetFromJsonAsync<Page<StockAdjustmentView>>($"/stock-adjustments?{query}", Ct))!;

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
