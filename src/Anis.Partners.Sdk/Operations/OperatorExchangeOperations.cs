using System.Net;
using System.Text.Json;
using Anis.Partners.Sdk.Models;
using Anis.Partners.Sdk.Signing;

namespace Anis.Partners.Sdk.Operations;

/// <summary>For a company that operates a transfer for Anis: every exchange on it, and refund requests.</summary>
public interface IOperatorExchangeOperations
{
    /// <summary>Gets one page. Without a window it covers the last 7 days. Needs <c>operator_exchanges:read</c>.</summary>
    Task<Page<OperatorExchange>> GetOperatorExchangesPageAsync(OperatorExchangesQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Gets exchanges across pages, preserving all original filters and page size.</summary>
    IAsyncEnumerable<OperatorExchange> GetOperatorExchangesAsync(OperatorExchangesQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Reads one exchange, with the decisions on the refunds this application asked for. An exchange that closed before
    /// Anis assigned the transfer is refused as <c>resource_not_found</c>.</summary>
    Task<OperatorExchange> GetAsync(Guid exchangeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks Anis to refund an exchange. The answer means the request waits for a decision, not that money moved: read the exchange
    /// to learn the decision. Never retried automatically. After a timeout, a connection failure, <c>request_timeout</c> or
    /// <c>dependency_unavailable</c>, call it again with the same key and the same request: it answers the same request id.
    /// Needs <c>operator_refunds:create</c>.
    /// </summary>
    Task<OperatorRefundAccepted> RequestRefundAsync(Guid exchangeId, Guid idempotencyKey, RequestOperatorRefundRequest request, CancellationToken cancellationToken = default);
}

internal sealed class OperatorExchangeOperations(PartnerTransport transport) : IOperatorExchangeOperations
{
    public Task<Page<OperatorExchange>> GetOperatorExchangesPageAsync(OperatorExchangesQuery? query = null, CancellationToken cancellationToken = default)
    {
        query ??= new();
        return transport.GetAsync<Page<OperatorExchange>>("/v1/operator/exchanges",
            ProductPaging.Query("v1/operator/exchanges",
                ("transferId", query.TransferId?.ToString("D")), ("status", ProductPaging.EnumValue(query.Status)),
                ("from", ProductPaging.Date(query.From)), ("to", ProductPaging.Date(query.To)),
                ("cursor", query.Cursor), ("pageSize", ProductPaging.Number(query.PageSize))), SignatureProfile.SafeRead, cancellationToken);
    }

    public IAsyncEnumerable<OperatorExchange> GetOperatorExchangesAsync(OperatorExchangesQuery? query = null, CancellationToken cancellationToken = default)
    {
        var filters = query ?? new();
        return ProductPaging.GetAsync((cursor, token) => GetOperatorExchangesPageAsync(filters with { Cursor = cursor }, token), filters.Cursor, cancellationToken);
    }

    public async Task<OperatorExchange> GetAsync(Guid exchangeId, CancellationToken cancellationToken = default)
    {
        var exchange = await transport.GetAsync<OperatorExchange>("/v1/operator/exchanges/{exchangeId}",
            $"v1/operator/exchanges/{exchangeId:D}", SignatureProfile.SafeRead, cancellationToken).ConfigureAwait(false);
        ProductOutcomes.RequireIdentity(exchange.ExchangeId, exchangeId);
        return exchange;
    }

    public async Task<OperatorRefundAccepted> RequestRefundAsync(Guid exchangeId, Guid idempotencyKey, RequestOperatorRefundRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (idempotencyKey == Guid.Empty)
            throw new ArgumentException("Persist a nonempty idempotency key before sending.", nameof(idempotencyKey));
        var (response, body) = await transport.PostOrderAsync("/v1/operator/exchanges/{exchangeId}/refund-requests",
            $"v1/operator/exchanges/{exchangeId:D}/refund-requests", request, idempotencyKey, cancellationToken).ConfigureAwait(false);
        using (response)
        {
            if (response.StatusCode != HttpStatusCode.Accepted)
                throw new JsonException("A refund request is acknowledged with HTTP 202 only.");
            var accepted = ProductOutcomes.Read<OperatorRefundAccepted>(body);
            ProductOutcomes.RequireIdentity(accepted.ExchangeId, exchangeId);
            return accepted;
        }
    }
}
