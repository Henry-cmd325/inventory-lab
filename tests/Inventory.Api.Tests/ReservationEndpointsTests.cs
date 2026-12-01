using System.Net;
using System.Net.Http.Json;
using CsCheck;
using Inventory.Api.Features.Stock.GetStock;
using Inventory.Api.Features.Stock.ReceiveStock;
using Inventory.Api.Features.Stock.ReleaseStock;
using Inventory.Api.Features.Stock.ReserveStock;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Api.Tests;

public class ReservationEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reserving_moves_units_from_available_to_reserved()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 10);

        var response = await client.PostAsJsonAsync($"/stock/{sku}/reservations", new ReserveStockRequest(4), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ReserveStockResponse(sku, 10, 4, 6), await response.Content.ReadFromJsonAsync<ReserveStockResponse>(Ct));
        Assert.Equal(new GetStockResponse(sku, 10, 4, 6), await Get(sku));
    }

    [Fact]
    public async Task Releasing_makes_units_available_again()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 10);
        await Reserve(sku, 4);

        var response = await client.PostAsJsonAsync($"/stock/{sku}/releases", new ReleaseStockRequest(3), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ReleaseStockResponse(sku, 10, 1, 9), await response.Content.ReadFromJsonAsync<ReleaseStockResponse>(Ct));
    }

    [Fact]
    public async Task Reserved_units_cannot_be_issued()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 5);
        await Reserve(sku, 3);

        var response = await client.PostAsJsonAsync($"/stock/{sku}/issues", new { quantity = 3 }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.Equal("Insufficient stock", problem?.Title);
        Assert.Equal($"Cannot issue 3 of {sku}: only 2 available (5 on hand, 3 reserved).", problem?.Detail);
        Assert.Equal(new GetStockResponse(sku, 5, 3, 2), await Get(sku));
    }

    [Fact]
    public async Task Reserving_more_than_available_answers_409()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 2);

        var response = await client.PostAsJsonAsync($"/stock/{sku}/reservations", new ReserveStockRequest(3), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Insufficient stock", (await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct))?.Title);
    }

    [Fact]
    public async Task Releasing_more_than_reserved_answers_409()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 5);
        await Reserve(sku, 1);

        var response = await client.PostAsJsonAsync($"/stock/{sku}/releases", new ReleaseStockRequest(2), Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        Assert.Equal("Not enough reserved", problem?.Title);
        Assert.Equal($"Cannot release 2 of {sku}: only 1 reserved.", problem?.Detail);
    }

    [Theory]
    [InlineData("reservations")]
    [InlineData("releases")]
    public async Task Unknown_sku_answers_404(string movement)
    {
        var response = await client.PostAsJsonAsync($"/stock/{ApiFactory.NewSku()}/{movement}", new ReserveStockRequest(1), Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Reading_an_unknown_sku_answers_404()
    {
        var response = await client.GetAsync($"/stock/{ApiFactory.NewSku()}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Reading_a_bad_sku_answers_400()
    {
        var response = await client.GetAsync("/stock/BAD_SKU", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("reservations", "OK-1", 0)]
    [InlineData("reservations", "OK-1", Quantity.Max + 1)]
    [InlineData("releases", "OK-1", -1)]
    [InlineData("releases", "BAD_SKU", 1)]
    public async Task Broken_rules_answer_400(string movement, string sku, int quantity)
    {
        var response = await client.PostAsJsonAsync($"/stock/{sku}/{movement}", new ReserveStockRequest(quantity), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_reservations_and_issues_never_promise_more_than_on_hand()
    {
        var sku = ApiFactory.NewSku();
        await Receive(sku, 10);

        var responses = await Task.WhenAll(Enumerable.Range(0, 30).Select(i =>
            client.PostAsJsonAsync($"/stock/{sku}/{(i % 2 == 0 ? "reservations" : "issues")}", new { quantity = 1 }, Ct)));

        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        var reserved = responses.Where((r, i) => i % 2 == 0 && r.StatusCode == HttpStatusCode.OK).Count();
        var issued = responses.Where((r, i) => i % 2 == 1 && r.StatusCode == HttpStatusCode.OK).Count();
        Assert.True(reserved + issued <= 10);

        var stock = await Get(sku);
        Assert.Equal(new GetStockResponse(sku, 10 - issued, reserved, 10 - issued - reserved), stock);
    }

    [Fact]
    public void Any_sequence_of_movements_and_reservations_over_http_matches_the_model() =>
        Commands.Sample(CheckAgainstModel, iter: 30);

    private enum Command { Receive, Issue, Reserve, Release, Get }

    private static readonly Gen<(Command Command, int Quantity)[]> Commands =
        Gen.Select(Gen.Enum<Command>(), Gen.Int[-2, 20]).Array[1, 20];

    private void CheckAgainstModel((Command Command, int Quantity)[] commands)
    {
        var sku = ApiFactory.NewSku();
        int onHand = 0, reserved = 0;
        var exists = false;

        foreach (var (command, quantity) in commands)
        {
            HttpResponseMessage response;
            HttpStatusCode expected;
            if (command == Command.Get)
            {
                response = client.GetAsync($"/stock/{sku}", Ct).GetAwaiter().GetResult();
                expected = exists ? HttpStatusCode.OK : HttpStatusCode.NotFound;
            }
            else
            {
                var path = command switch
                {
                    Command.Receive => "receipts",
                    Command.Issue => "issues",
                    Command.Reserve => "reservations",
                    _ => "releases",
                };
                response = client.PostAsJsonAsync($"/stock/{sku}/{path}", new { quantity }, Ct).GetAwaiter().GetResult();

                var available = onHand - reserved;
                if (quantity < 1) expected = HttpStatusCode.BadRequest;
                else if (command != Command.Receive && !exists) expected = HttpStatusCode.NotFound;
                else if (command is Command.Issue or Command.Reserve && quantity > available) expected = HttpStatusCode.Conflict;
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
            }

            Assert.Equal(expected, response.StatusCode);
            if (expected == HttpStatusCode.OK && command != Command.Receive && command != Command.Issue)
            {
                var body = response.Content.ReadFromJsonAsync<GetStockResponse>(Ct).GetAwaiter().GetResult();
                Assert.Equal(new GetStockResponse(sku, onHand, reserved, onHand - reserved), body);
            }
        }
    }

    private async Task<GetStockResponse?> Get(string sku) =>
        await client.GetFromJsonAsync<GetStockResponse>($"/stock/{sku}", Ct);

    private async Task Receive(string sku, int quantity) =>
        (await client.PostAsJsonAsync($"/stock/{sku}/receipts", new ReceiveStockRequest(quantity), Ct)).EnsureSuccessStatusCode();

    private async Task Reserve(string sku, int quantity) =>
        (await client.PostAsJsonAsync($"/stock/{sku}/reservations", new ReserveStockRequest(quantity), Ct)).EnsureSuccessStatusCode();
}
