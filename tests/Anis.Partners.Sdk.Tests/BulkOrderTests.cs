using System.Net;
using System.Text;
using System.Text.Json;
using Anis.Partners.Sdk.Errors;
using Anis.Partners.Sdk.Models;

namespace Anis.Partners.Sdk.Tests;

/// <summary>Several cards in one order, through the real pipeline: what is sent, every outcome, and what never leaves.</summary>
public sealed class BulkOrderTests
{
    private static readonly Guid Wallet = Guid.Parse("2f1c8a94-6d37-4e52-b8a1-0c9e5d3f7b26");
    private static readonly Guid Operation = Guid.Parse("9b2e4f17-3c6a-4d58-b0e1-7a5c8d2f6b34");
    private static readonly Guid Invoice = Guid.Parse("c1a7e2d9-5b64-4f18-9e03-2d7a6c4b8f51");
    private static readonly Guid Google = Guid.Parse("8d4b1e73-9a25-4c60-8f37-6b2e9d5a1c48");
    private static readonly Guid Itunes = Guid.Parse("5e7c2a91-4f38-4d06-9b1a-8c3d6e0f2b57");

    private static BulkOrderLineRequest Line(Guid card, int quantity, decimal price, string currency = "LYD")
        => new() { CardId = card, Quantity = quantity, ExpectedUnitPrice = new Money(price, currency) };

    private static CreateBulkOrderRequest Of(params BulkOrderLineRequest[] lines)
        => new() { Lines = lines, ExpectedTotal = CreateBulkOrderRequest.TotalOf(lines) };

    private static CreateBulkOrderRequest Order => Of(Line(Google, 2, 10.500m), Line(Itunes, 1, 22.000m)) with { ExternalReference = "DEMO-000001" };

    [Fact]
    public async Task The_lines_go_out_as_the_contract_writes_them()
    {
        using var fixture = Answering(HttpStatusCode.Created, $$"""{"operationId":"{{Operation:D}}","status":"completed"}""");

        await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        var request = Assert.Single(fixture.Stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"/v1/wallets/{Wallet:D}/bulk-orders", request.RequestUri!.AbsolutePath);
        Assert.Equal(Operation.ToString("D"), Assert.Single(request.Headers.GetValues("Idempotency-Key")));
        Assert.Equal(
            $$$"""{"lines":[{"cardId":"{{{Google:D}}}","quantity":2,"expectedUnitPrice":{"amount":"10.500","currency":"LYD"}},{"cardId":"{{{Itunes:D}}}","quantity":1,"expectedUnitPrice":{"amount":"22.000","currency":"LYD"}}],"expectedTotal":{"amount":"43.000","currency":"LYD"},"externalReference":"DEMO-000001","useAllowedDebt":false}""",
            Encoding.UTF8.GetString(fixture.Stub.RequestBodies[0]!));
    }

    [Fact]
    public async Task A_completed_bulk_order_carries_one_invoice_its_lines_and_every_code()
    {
        using var fixture = Answering(HttpStatusCode.Created, VectorBody("RS-011-bulk-order-201-created"));

        var result = await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        var completed = Assert.IsType<OrderCompleted>(result);
        Assert.Equal(Invoice, completed.Order.InvoiceId);
        Assert.Null(completed.Order.CardId);
        Assert.Null(completed.Order.Quantity);
        Assert.Equal(
            [(Google, 2, 21.000m), (Itunes, 1, 22.000m)],
            completed.Order.Lines!.Select(line => (line.CardId, line.Quantity, line.Total!.Value.Amount)));
        Assert.Equal([Google, Google, Itunes], completed.Credentials.Select(credential => credential.Card!.Id));
    }

    [Fact]
    public async Task A_resume_that_recovers_the_lost_answer_still_delivers_the_codes()
    {
        using var fixture = Answering(HttpStatusCode.OK, VectorBody("RS-011-bulk-order-201-created"));

        var result = await fixture.Client.Orders.ResumeBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        Assert.Equal(3, Assert.IsType<OrderCompleted>(result).Credentials.Count);
        Assert.Equal($"/v1/wallets/{Wallet:D}/bulk-orders", Assert.Single(fixture.Stub.Requests).RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task A_replay_keeps_the_invoice_and_the_lines_and_carries_no_codes()
    {
        using var fixture = Answering(
            HttpStatusCode.Created,
            $$$"""{"operationId":"{{{Operation:D}}}","status":"completed","invoiceId":"{{{Invoice:D}}}","lines":[{"cardId":"{{{Google:D}}}","quantity":2,"total":{"amount":"21.000","currency":"LYD"}}]}""");
        fixture.Stub.IdempotencyReplayed = true;

        var result = await fixture.Client.Orders.ResumeBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        var replayed = Assert.IsType<OrderReplayed>(result);
        Assert.Equal(Invoice, replayed.Order.InvoiceId);
        Assert.Equal(Google, Assert.Single(replayed.Order.Lines!).CardId);
        Assert.Null(replayed.Order.SoldCards);
    }

    [Fact]
    public async Task A_202_is_processing_and_names_the_lines()
    {
        using var fixture = Answering(
            HttpStatusCode.Accepted,
            $$$"""{"operationId":"{{{Operation:D}}}","status":"processing","lines":[{"cardId":"{{{Google:D}}}","quantity":2}]}""");

        var result = await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(Assert.IsType<OrderProcessing>(result).Order.Lines!).Total);
    }

    [Fact]
    public async Task A_refusal_names_every_card_that_caused_it_with_its_own_code()
    {
        using var fixture = Answering(
            HttpStatusCode.Conflict,
            $$$"""{"type":"about:blank","title":"t","status":409,"code":"card_unavailable","extensions":{"lines":[{"cardId":"{{{Google:D}}}","code":"card_unavailable"},{"cardId":"{{{Itunes:D}}}","code":"a_code_from_the_future"}]}}""");

        var result = await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        var refusal = Assert.IsType<OrderNotPlaced>(result).Refusal;
        Assert.Equal(PartnerErrorCode.CardUnavailable, refusal.Code);
        Assert.Equal(
            [
                new RefusedOrderLine(Google, PartnerErrorCode.CardUnavailable, "card_unavailable"),
                new RefusedOrderLine(Itunes, PartnerErrorCodes.Parse("a_code_from_the_future"), "a_code_from_the_future"),
            ],
            refusal.RefusedLines);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""","extensions":null""")]
    [InlineData(""","extensions":{"lines":"none"}""")]
    [InlineData(""","extensions":{"lines":[1,{"cardId":"not-a-guid","code":"price_changed"},{"cardId":7,"code":"x"},{"code":"x"}]}""")]
    public async Task A_refusal_that_names_no_readable_card_is_still_the_refusal(string extensions)
    {
        using var fixture = Answering(
            HttpStatusCode.Conflict,
            $$$"""{"type":"about:blank","title":"t","status":409,"code":"insufficient_balance"{{{extensions}}}}""");

        var result = await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        var refusal = Assert.IsType<OrderNotPlaced>(result).Refusal;
        Assert.IsType<InsufficientBalanceException>(refusal);
        Assert.Empty(refusal.RefusedLines);
    }

    [Fact]
    public async Task An_outage_leaves_the_outcome_unknown()
    {
        using var fixture = Answering(HttpStatusCode.ServiceUnavailable, """{"type":"about:blank","title":"t","status":503,"code":"dependency_unavailable"}""");

        var result = await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, Order, TestContext.Current.CancellationToken);

        Assert.IsType<OrderOutcomeUnknown>(result);
    }

    public static TheoryData<string, CreateBulkOrderRequest> Mistakes()
    {
        var twentyOne = Enumerable.Range(0, 21).Select(_ => Line(Guid.NewGuid(), 1, 1m)).ToArray();

        return new()
        {
            { "no lines", new CreateBulkOrderRequest { Lines = [], ExpectedTotal = new Money(1m, "LYD") } },
            { "21 lines", Of(twentyOne) },
            { "101 cards", Of(Line(Google, 100, 1m), Line(Itunes, 1, 1m)) },
            { "quantities that would overflow", Of(Line(Google, int.MaxValue, 1m), Line(Itunes, int.MaxValue, 1m)) },
            { "a zero quantity", Of(Line(Google, 0, 1m), Line(Itunes, 1, 1m)) },
            { "a zero price", Of(Line(Google, 1, 0m), Line(Itunes, 1, 1m)) },
            { "one card twice", Of(Line(Google, 1, 1m), Line(Google, 1, 1m)) },
            { "two currencies", Of(Line(Google, 1, 1m), Line(Itunes, 1, 1m, "USD")) },
            { "a wrong total", Order with { ExpectedTotal = new Money(43.001m, "LYD") } },
        };
    }

    [Theory]
    [MemberData(nameof(Mistakes), DisableDiscoveryEnumeration = true)]
    public async Task A_mistake_in_the_lines_never_leaves(string mistake, CreateBulkOrderRequest order)
    {
        using var fixture = Answering(HttpStatusCode.Created, "{}");

        var failure = await Record.ExceptionAsync(
            () => fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, order, TestContext.Current.CancellationToken));

        Assert.True(failure is ArgumentException, mistake);
        Assert.Empty(fixture.Stub.Requests);
    }

    [Fact]
    public async Task Twenty_lines_of_one_hundred_cards_are_accepted()
    {
        using var fixture = Answering(HttpStatusCode.Created, $$"""{"operationId":"{{Operation:D}}","status":"completed"}""");
        var order = Of([.. Enumerable.Range(0, 20).Select(_ => Line(Guid.NewGuid(), 5, 99999.999m))]) with { ExternalReference = new string('A', 100) };

        await fixture.Client.Orders.CreateBulkAsync(Wallet, Operation, order, TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(fixture.Stub.RequestBodies)!.Length <= 8192);
    }

    private static PipelineFixture Answering(HttpStatusCode status, string body)
    {
        var fixture = new PipelineFixture();
        fixture.Stub.Status = status;
        fixture.Stub.NoStore = true;
        fixture.Stub.Body = body;

        if ((int)status < 300)
            fixture.Stub.Location = $"/v1/orders/{Operation:D}";

        return fixture;
    }

    private static string VectorBody(string id)
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "response", $"{id}.json")))
            .RootElement.GetProperty("response").GetProperty("bodyUtf8").GetString()!;
}
