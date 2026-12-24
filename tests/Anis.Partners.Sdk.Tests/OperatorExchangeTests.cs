using System.Net;
using System.Text;
using System.Text.Json;
using Anis.Partners.Sdk.Errors;
using Anis.Partners.Sdk.Models;

namespace Anis.Partners.Sdk.Tests;

/// <summary>A transfer operator's calls through the real pipeline: what is sent, what is read, and what is never logged.</summary>
public sealed class OperatorExchangeTests
{
    private static readonly Guid Exchange = Guid.Parse("7d4e1a90-5b2c-4e7f-8a13-0c9d6e2b4f81");
    private static readonly Guid Transfer = Guid.Parse("e7c2a9d4-1b3f-4a85-9c60-8d2e4f7b1a93");
    private static readonly Guid Key = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Request = Guid.Parse("3f0a5c1e-8d27-4b96-9e42-71c5d8a6b013");

    private static readonly RequestOperatorRefundRequest Full = new() { Type = OperatorRefundType.Full, Reason = "The order cannot be delivered" };

    private static string Body(string status = "refundAwaitingApproval") => $$$"""
        {"exchangeId":"{{{Exchange:D}}}","number":4021,"status":"{{{status}}}","transfer":{"id":"{{{Transfer:D}}}","title":"Demo transfer"},
        "payout":{"amount":"250.000","currency":{"name":"USD"}},"price":{"amount":"1310.000","currency":"LYD"},
        "extraFee":{"amount":"0.000","currency":"LYD"},"commission":{"amount":"10.000","currency":"LYD"},
        "total":{"amount":"1320.000","currency":"LYD"},"location":{"id":"4b9e1a52-6c3d-4e07-8f21-9a0b1c2d3e4f"},
        "recipient":[{"key":"account","value":"demo-account"},{"key":"nickname","value":""}],"note":"demo-note",
        "requestedAt":"2030-01-01T10:00:00Z","refundedPayout":"0.000","refundRequests":[{"requestId":"{{{Request:D}}}","type":"full",
        "reason":"The order cannot be delivered","status":"pending","requestedAt":"2030-01-02T08:30:00Z"}]}
        """;

    [Fact]
    public async Task Every_filter_is_sent_and_the_next_page_keeps_them()
    {
        using var fixture = Answering(HttpStatusCode.OK, $$"""{"items":[{{Body()}}],"nextCursor":"n+1/="}""");
        var query = new OperatorExchangesQuery
        {
            TransferId = Transfer,
            Status = OperatorExchangeStatus.RefundAwaitingApproval,
            From = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2030, 1, 8, 0, 0, 0, TimeSpan.Zero),
            PageSize = 100,
        };

        var page = await fixture.Client.OperatorExchanges.GetOperatorExchangesPageAsync(query, TestContext.Current.CancellationToken);
        await fixture.Client.OperatorExchanges.GetOperatorExchangesPageAsync(query with { Cursor = page.NextCursor }, TestContext.Current.CancellationToken);

        Assert.Equal(Exchange, Assert.Single(page.Items).ExchangeId);
        Assert.Equal("/v1/operator/exchanges", fixture.Stub.Requests[0].RequestUri!.AbsolutePath);
        const string filters = "?transferId=e7c2a9d4-1b3f-4a85-9c60-8d2e4f7b1a93&status=refundAwaitingApproval&from=2030-01-01T00%3A00%3A00.0000000Z&to=2030-01-08T00%3A00%3A00.0000000Z";
        Assert.Equal(filters + "&pageSize=100", fixture.Stub.Requests[0].RequestUri!.Query);
        Assert.Equal(filters + "&cursor=n%2B1%2F%3D&pageSize=100", fixture.Stub.Requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task The_last_page_ends_the_enumeration()
    {
        using var fixture = Answering(HttpStatusCode.OK, $$"""{"items":[{{Body()}}],"nextCursor":null}""");
        var seen = 0;

        await foreach (var exchange in fixture.Client.OperatorExchanges.GetOperatorExchangesAsync(cancellationToken: TestContext.Current.CancellationToken))
            seen += exchange.Number == 4021 ? 1 : 0;

        Assert.Equal(1, seen);
        Assert.Equal(string.Empty, Assert.Single(fixture.Stub.Requests).RequestUri!.Query);
    }

    [Fact]
    public async Task An_exchange_carries_its_amounts_an_empty_optional_value_and_the_waiting_request()
    {
        using var fixture = Answering(HttpStatusCode.OK, Body());

        var exchange = await fixture.Client.OperatorExchanges.GetAsync(Exchange, TestContext.Current.CancellationToken);

        Assert.Equal((OperatorExchangeStatus.RefundAwaitingApproval, "250.000", 1320.000m), (exchange.Status, exchange.Payout.Amount, exchange.Total.Amount));
        Assert.Equal(["demo-account", ""], exchange.Recipient.Select(value => value.Value));
        var refund = Assert.Single(exchange.RefundRequests);
        Assert.Equal((Request, OperatorRefundType.Full, OperatorRefundStatus.Pending), (refund.RequestId, refund.Type, refund.Status));
        Assert.Null(refund.DecidedAt);
        Assert.DoesNotContain("demo-", exchange.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_state_from_the_future_is_unknown_and_the_exchange_is_still_read()
    {
        using var fixture = Answering(HttpStatusCode.OK, Body("aStateFromTheFuture"));

        Assert.Equal(OperatorExchangeStatus.Unknown, (await fixture.Client.OperatorExchanges.GetAsync(Exchange, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task An_answer_about_another_exchange_is_refused()
    {
        using var fixture = Answering(HttpStatusCode.OK, Body());

        await Assert.ThrowsAsync<JsonException>(() => fixture.Client.OperatorExchanges.GetAsync(Transfer, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_full_refund_sends_the_saved_key_and_no_amount_and_answers_the_request_id()
    {
        using var fixture = Accepted();

        var accepted = await fixture.Client.OperatorExchanges.RequestRefundAsync(Exchange, Key, Full, TestContext.Current.CancellationToken);

        Assert.Equal((Exchange, Request, OperatorExchangeStatus.RefundAwaitingApproval), (accepted.ExchangeId, accepted.RequestId, accepted.ExchangeStatus));
        var sent = Assert.Single(fixture.Stub.Requests);
        Assert.Equal($"/v1/operator/exchanges/{Exchange:D}/refund-requests", sent.RequestUri!.AbsolutePath);
        Assert.Equal(Key.ToString("D"), Assert.Single(sent.Headers.GetValues("Idempotency-Key")));
        Assert.Contains("\"idempotency-key\"", Assert.Single(sent.Headers.GetValues("Signature-Input")), StringComparison.Ordinal);
        Assert.Equal("""{"type":"full","reason":"The order cannot be delivered"}""", Encoding.UTF8.GetString(fixture.Stub.RequestBodies[0]!));
    }

    [Fact]
    public async Task A_partial_refund_sends_its_amount_as_written()
    {
        using var fixture = Accepted();

        await fixture.Client.OperatorExchanges.RequestRefundAsync(
            Exchange, Key, Full with { Type = OperatorRefundType.Partial, RefundedPayout = "12.500" }, TestContext.Current.CancellationToken);

        Assert.Equal(
            """{"type":"partial","refundedPayout":"12.500","reason":"The order cannot be delivered"}""",
            Encoding.UTF8.GetString(fixture.Stub.RequestBodies[0]!));
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "refund_request_pending", PartnerErrorCode.RefundRequestPending)]
    [InlineData(HttpStatusCode.Conflict, "refund_not_allowed", PartnerErrorCode.RefundNotAllowed)]
    [InlineData(HttpStatusCode.Conflict, "idempotency_conflict", PartnerErrorCode.IdempotencyConflict)]
    [InlineData(HttpStatusCode.NotFound, "resource_not_found", PartnerErrorCode.ResourceNotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "dependency_unavailable", PartnerErrorCode.DependencyUnavailable)]
    public async Task A_refund_refusal_is_typed_and_sent_only_once(HttpStatusCode status, string code, PartnerErrorCode expected)
    {
        using var fixture = Answering(status, $$"""{"type":"about:blank","title":"t","status":{{(int)status}},"code":"{{code}}"}""");

        var refusal = await Assert.ThrowsAnyAsync<AnisApiException>(
            () => fixture.Client.OperatorExchanges.RequestRefundAsync(Exchange, Key, Full, TestContext.Current.CancellationToken));

        Assert.Equal(expected, refusal.Code);
        Assert.Single(fixture.Stub.Requests);
    }

    [Fact]
    public async Task An_empty_key_never_leaves_the_machine()
    {
        using var fixture = Accepted();

        await Assert.ThrowsAsync<ArgumentException>(
            () => fixture.Client.OperatorExchanges.RequestRefundAsync(Exchange, Guid.Empty, Full, TestContext.Current.CancellationToken));

        Assert.Empty(fixture.Stub.Requests);
    }

    private static PipelineFixture Accepted() => Answering(
        HttpStatusCode.Accepted, $$"""{"exchangeId":"{{Exchange:D}}","requestId":"{{Request:D}}","exchangeStatus":"refundAwaitingApproval"}""");

    private static PipelineFixture Answering(HttpStatusCode status, string body)
    {
        var fixture = new PipelineFixture();
        fixture.Stub.Status = status;
        fixture.Stub.NoStore = true;
        fixture.Stub.Body = body;
        return fixture;
    }
}
