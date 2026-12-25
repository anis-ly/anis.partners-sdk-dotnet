using System.Net;
using System.Text.Json;
using Anis.Partners.Sdk.Observability;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Anis.Partners.Sdk.Errors;
using Anis.Partners.Sdk.Models;
using Anis.Partners.Sdk.Signing;

namespace Anis.Partners.Sdk.Operations;

/// <summary>Buying, and recovering a purchase whose outcome was never delivered.</summary>
internal sealed class OrderOperations(
    PartnerTransport transport,
    ILogger<OrderOperations>? logger = null) : IOrderOperations
{
    private const string IdempotencyReplayedHeader = "Idempotency-Replayed";
    // How long to wait before a resume when Anis named no Retry-After.
    private static readonly TimeSpan DefaultResumeDelay = TimeSpan.FromSeconds(5);
    // How long to wait before resuming an order refused at the door: restoring access or fixing how the request
    // is signed takes a person, so resuming every few seconds only repeats the refusal.
    private static readonly TimeSpan DoorRefusalResumeDelay = TimeSpan.FromSeconds(60);

    private readonly ILogger _logger = logger ?? NullLogger<OrderOperations>.Instance;

    public Task<OrderResult> CreateAsync(Guid walletId, Guid operationId, CreateOrderRequest order, CancellationToken cancellationToken = default)
        => SendAsync(walletId, operationId, order, resuming: false, cancellationToken);

    /// <remarks>
    /// The same call on the wire as <see cref="CreateAsync"/>: a signed POST under that idempotency key.
    /// Two names because the intent differs and the wrong one is expensive — CreateAsync with a NEW
    /// operation id after a 202 buys the cards a second time — and because ResumeAsync has no overload
    /// that mints an id.
    /// </remarks>
    public Task<OrderResult> ResumeAsync(Guid walletId, Guid operationId, CreateOrderRequest order, CancellationToken cancellationToken = default)
        => SendAsync(walletId, operationId, order, resuming: true, cancellationToken);

    public Task<OrderResult> CreateBulkAsync(Guid walletId, Guid operationId, CreateBulkOrderRequest order, CancellationToken cancellationToken = default)
        => SendAsync(walletId, operationId, order, resuming: false, cancellationToken);

    public Task<OrderResult> ResumeBulkAsync(Guid walletId, Guid operationId, CreateBulkOrderRequest order, CancellationToken cancellationToken = default)
        => SendAsync(walletId, operationId, order, resuming: true, cancellationToken);

    public Task<Order> GetAsync(Guid operationId, CancellationToken cancellationToken = default)
        => transport.GetAsync<Order>("/v1/orders/{operationId}", $"v1/orders/{operationId:D}", SignatureProfile.SafeRead, cancellationToken);

    private Task<OrderResult> SendAsync(Guid walletId, Guid operationId, CreateOrderRequest order, bool resuming, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        Guard(order);

        return SendAsync("/v1/wallets/{walletId}/orders", $"v1/wallets/{walletId:D}/orders", operationId, order, resuming, cancellationToken);
    }

    private Task<OrderResult> SendAsync(Guid walletId, Guid operationId, CreateBulkOrderRequest order, bool resuming, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        Guard(order);

        return SendAsync("/v1/wallets/{walletId}/bulk-orders", $"v1/wallets/{walletId:D}/bulk-orders", operationId, order, resuming, cancellationToken);
    }

    // One path for both kinds of order: what an answer means never depends on how many cards were ordered.
    private async Task<OrderResult> SendAsync<TOrder>(string route, string path, Guid operationId, TOrder order, bool resuming, CancellationToken cancellationToken)
    {
        try
        {
            var (response, body) = await transport
                .PostOrderAsync(route, path, order, operationId, cancellationToken)
                .ConfigureAwait(false);

            using (response)
                return Classify(operationId, response, body);
        }
        catch (AnisApiException refusal)
        {
            return Refused(operationId, refusal, resuming);
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            // The caller stopped the call. The purchase may still have happened, so it is counted as unknown,
            // but the cancellation is the caller's own and goes back to them as .NET's usual exception.
            ReportUnknown(operationId, AnisPartnersTelemetry.NoAnswerReason(exception, cancellationToken));

            throw;
        }
        catch (Exception exception) when (exception is not RequestSigningException)
        {
            // No answer, or none that can be trusted or read: the order may have been placed. A signer failure is
            // excluded because nothing was sent.
            return Unknown(operationId, AnisPartnersTelemetry.NoAnswerReason(exception, cancellationToken), exception, suggestedDelay: null);
        }
    }

    private OrderResult Classify(Guid operationId, HttpResponseMessage response, byte[] body)
    {
        var value = JsonSerializer.Deserialize<Order>(body, AnisJson.Options);

        if (value is null)
        {
            // A verified success that says nothing: the order may well have completed.
            return Unknown(
                operationId,
                "empty_body",
                AnisApiExceptionFactory.EmptyBody(response.StatusCode),
                suggestedDelay: null);
        }

        // 202: admitted, no outcome. Recovery is a repeated signed POST, never a GET loop.
        if (response.StatusCode is HttpStatusCode.Accepted)
        {
            return Report(new OrderProcessing(
                value,
                AnisApiExceptionFactory.RetryAfterOf(response) ?? DefaultResumeDelay,
                response.Headers.Location), "processing");
        }

        // Credentials in the body decide it, and nothing else does. The response that FIRST reports a
        // completion carries them — the fresh 201, or the 200 a resume receives when the first answer was
        // lost — and it is the only chance to read them under orders:create. Letting a header route such a
        // response into the "replayed, nothing here" branch would drop cards the partner paid for, so the
        // replay marker is consulted only when there are no credentials to lose.
        if (value.SoldCards is { Count: > 0 })
            return Report(new OrderCompleted(value), "completed");

        // The covered replay marker with no credentials: an order whose outcome was already delivered.
        // Identifiers and state only; reading the codes again is a reveal.
        var replayed = response.Headers.TryGetValues(IdempotencyReplayedHeader, out var values)
            && values.Any(value => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase));

        if (replayed)
            return Report(new OrderReplayed(value), "replayed");

        return Report(new OrderCompleted(value), "completed");
    }

    // A refusal marked replayed is the order's recorded final answer. Any other refusal of a RESUME was decided before
    // the order was looked at, so it says nothing about the earlier attempt, whose outcome stays unknown.
    private OrderResult Refused(Guid operationId, AnisApiException refusal, bool resuming)
    {
        if (refusal.OrderOutcome is OrderRefusalOutcome.NotPlaced && (refusal.IsReplayed || !resuming))
            return new OrderNotPlaced(operationId, refusal);

        return Unknown(
            operationId,
            refusal.RawCode ?? "refused",
            refusal,
            refusal.RetryAfter ?? (OrderRefusals.RefusedAtTheDoor(refusal.Code) ? DoorRefusalResumeDelay : null));
    }

    private OrderOutcomeUnknown Unknown(Guid operationId, string reason, Exception cause, TimeSpan? suggestedDelay)
    {
        ReportUnknown(operationId, reason);

        return new OrderOutcomeUnknown(operationId, suggestedDelay ?? DefaultResumeDelay, cause);
    }

    private OrderResult Report(OrderResult result, string outcome)
    {
        AnisPartnersTelemetry.OrderOutcomes.Add(
            1,
            new KeyValuePair<string, object?>(AnisPartnersTelemetry.Tags.Client, transport.ClientName),
            new KeyValuePair<string, object?>(AnisPartnersTelemetry.Tags.OrderOutcome, outcome));

        // The operation id, never the credentials the completed case carries.
        Log.OrderOutcome(_logger, result.OperationId, outcome);

        return result;
    }

    private void ReportUnknown(Guid operationId, string reason)
    {
        AnisPartnersTelemetry.OrderOutcomes.Add(
            1,
            new KeyValuePair<string, object?>(AnisPartnersTelemetry.Tags.Client, transport.ClientName),
            new KeyValuePair<string, object?>(AnisPartnersTelemetry.Tags.OrderOutcome, "unknown"),
            new KeyValuePair<string, object?>(AnisPartnersTelemetry.Tags.ErrorType, reason));

        Log.OrderOutcomeUnknown(_logger, operationId, reason);
    }

    // The gateway refuses a total that is not unit times quantity, computed without floating point, and a price that
    // is not positive. Doing the checks here turns a 422 round trip into an exception at the call site, where the
    // arithmetic that produced it is still visible.
    private static void Guard(CreateOrderRequest order)
    {
        if (order.Quantity < 1)
            throw new ArgumentOutOfRangeException(nameof(order), order.Quantity, "An order must be for at least one card.");

        // Compared on the wire form, so an amount that rounds to 0.000 at scale three is refused too.
        if (order.ExpectedUnitPrice.Amount <= 0 || order.ExpectedUnitPrice.ToWireAmount() == "0.000")
            throw new ArgumentOutOfRangeException(nameof(order), order.ExpectedUnitPrice.Amount, "ExpectedUnitPrice must be greater than zero.");

        var expected = order.ExpectedUnitPrice.Multiply(order.Quantity);

        if (expected.Amount != order.ExpectedTotal.Amount)
        {
            throw new ArgumentException(
                $"ExpectedTotal is {order.ExpectedTotal.ToWireAmount()} but unit times quantity is "
                + $"{expected.ToWireAmount()}. The gateway computes this without floating point and refuses a "
                + "mismatch; use Money.Multiply rather than a double.",
                nameof(order));
        }

        if (!string.Equals(order.ExpectedUnitPrice.Currency, order.ExpectedTotal.Currency, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "ExpectedUnitPrice and ExpectedTotal must carry the same currency.",
                nameof(order));
        }
    }

    // The gateway's rules for the lines, for the same reason as above.
    private static void Guard(CreateBulkOrderRequest order)
    {
        ArgumentNullException.ThrowIfNull(order.Lines, nameof(order));

        if (order.Lines.Count is < 1 or > CreateBulkOrderRequest.MaxLines)
            throw new ArgumentException($"A bulk order takes 1 to {CreateBulkOrderRequest.MaxLines} lines, not {order.Lines.Count}.", nameof(order));

        foreach (var line in order.Lines)
        {
            ArgumentNullException.ThrowIfNull(line, nameof(order));

            if (line.Quantity < 1)
                throw new ArgumentOutOfRangeException(nameof(order), line.Quantity, "Every line must be for at least one card.");

            if (line.ExpectedUnitPrice.Amount <= 0 || line.ExpectedUnitPrice.ToWireAmount() == "0.000")
                throw new ArgumentOutOfRangeException(nameof(order), line.ExpectedUnitPrice.Amount, "ExpectedUnitPrice must be greater than zero.");

            if (!string.Equals(line.ExpectedUnitPrice.Currency, order.ExpectedTotal.Currency, StringComparison.Ordinal))
                throw new ArgumentException("Every line and ExpectedTotal must carry the same currency.", nameof(order));
        }

        if (order.Lines.Select(line => line.CardId).Distinct().Count() != order.Lines.Count)
            throw new ArgumentException("Each card appears in one line only; put its whole quantity there.", nameof(order));

        // Added as long, so two huge quantities are refused rather than overflowing.
        var cards = order.Lines.Sum(line => (long)line.Quantity);

        if (cards > CreateBulkOrderRequest.MaxCards)
            throw new ArgumentOutOfRangeException(nameof(order), cards, $"A bulk order takes at most {CreateBulkOrderRequest.MaxCards} cards over all its lines.");

        var expected = CreateBulkOrderRequest.TotalOf(order.Lines);

        if (expected.Amount != order.ExpectedTotal.Amount)
        {
            throw new ArgumentException(
                $"ExpectedTotal is {order.ExpectedTotal.ToWireAmount()} but the lines add up to {expected.ToWireAmount()}. "
                + "Use CreateBulkOrderRequest.TotalOf rather than a double.",
                nameof(order));
        }
    }
}
