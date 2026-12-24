using System.Text.Json.Serialization;

namespace Anis.Partners.Sdk.Models;

/// <summary>The state of an exchange as the operator of its transfer sees it.</summary>
[JsonConverter(typeof(ProductStatusConverter<OperatorExchangeStatus>))]
public enum OperatorExchangeStatus
{
    /// <summary>A value this SDK does not recognize.</summary>
    Unknown = 0,

    /// <summary>AwaitingPayment.</summary>
    AwaitingPayment = 1,

    /// <summary>PaymentFailed.</summary>
    PaymentFailed = 2,

    /// <summary>InProgress.</summary>
    InProgress = 3,

    /// <summary>RejectedAwaitingRefund.</summary>
    RejectedAwaitingRefund = 4,

    /// <summary>RejectedWithRefund.</summary>
    RejectedWithRefund = 5,

    /// <summary>SuspendedDataError.</summary>
    SuspendedDataError = 6,

    /// <summary>Completed.</summary>
    Completed = 7,

    /// <summary>Reserved.</summary>
    Reserved = 8,

    /// <summary>Completing.</summary>
    Completing = 9,

    /// <summary>Transferred.</summary>
    Transferred = 10,

    /// <summary>Pending.</summary>
    Pending = 11,

    /// <summary>PartiallyRefundedAwaitingRefund.</summary>
    PartiallyRefundedAwaitingRefund = 12,

    /// <summary>PartiallyRefunded.</summary>
    PartiallyRefunded = 13,

    /// <summary>A refund request waits for a decision; the exchange is locked.</summary>
    RefundAwaitingApproval = 14,
}

/// <summary>How much of an exchange a refund request covers.</summary>
[JsonConverter(typeof(ProductStatusConverter<OperatorRefundType>))]
public enum OperatorRefundType
{
    /// <summary>A value this SDK does not recognize.</summary>
    Unknown = 0,

    /// <summary>The whole exchange.</summary>
    Full = 1,

    /// <summary>Part of the payout. Not generally available yet.</summary>
    Partial = 2,
}

/// <summary>Where a refund request stands.</summary>
[JsonConverter(typeof(ProductStatusConverter<OperatorRefundStatus>))]
public enum OperatorRefundStatus
{
    /// <summary>A value this SDK does not recognize.</summary>
    Unknown = 0,

    /// <summary>Waiting for a decision by Anis staff.</summary>
    Pending = 1,

    /// <summary>Anis approved the refund.</summary>
    Approved = 2,

    /// <summary>Anis rejected the request; read the rejection reason.</summary>
    Rejected = 3,
}

/// <summary>The transfer an exchange was bought on.</summary>
public sealed record OperatorTransferReference
{
    /// <summary>The transfer id; use it as the list filter.</summary>
    [JsonPropertyName("id")] public required Guid Id { get; init; }

    /// <summary>The transfer name.</summary>
    [JsonPropertyName("title")] public required string Title { get; init; }
}

/// <summary>Where an exchange is delivered.</summary>
public sealed record OperatorExchangeLocation
{
    /// <summary>The location id.</summary>
    [JsonPropertyName("id")] public required Guid Id { get; init; }

    /// <summary>The location name, when it has one.</summary>
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; init; }
}

/// <summary>A refund this application asked for.</summary>
public sealed record OperatorRefundRequest
{
    /// <summary>The id the refund call returned.</summary>
    [JsonPropertyName("requestId")] public required Guid RequestId { get; init; }

    /// <summary>Full or partial.</summary>
    [JsonPropertyName("type")] public required OperatorRefundType Type { get; init; }

    /// <summary>The amount asked for, in the payout currency; only on a partial request.</summary>
    [JsonPropertyName("refundedPayout")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RefundedPayout { get; init; }

    /// <summary>The reason given.</summary>
    [JsonPropertyName("reason")] public required string Reason { get; init; }

    /// <summary>Pending until Anis decides.</summary>
    [JsonPropertyName("status")] public required OperatorRefundStatus Status { get; init; }

    /// <summary>When it was asked for.</summary>
    [JsonPropertyName("requestedAt")] public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>When Anis decided.</summary>
    [JsonPropertyName("decidedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>Why Anis rejected it.</summary>
    [JsonPropertyName("rejectionReason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RejectionReason { get; init; }
}

/// <summary>An exchange on a transfer this application operates. It holds the recipient's personal data and never says who bought it.</summary>
public sealed record OperatorExchange
{
    /// <summary>The exchange id.</summary>
    [JsonPropertyName("exchangeId")] public required Guid ExchangeId { get; init; }

    /// <summary>The exchange number people see.</summary>
    [JsonPropertyName("number")] public required int Number { get; init; }

    /// <summary>The state of the exchange.</summary>
    [JsonPropertyName("status")] public required OperatorExchangeStatus Status { get; init; }

    /// <summary>The transfer the exchange was bought on.</summary>
    [JsonPropertyName("transfer")] public required OperatorTransferReference Transfer { get; init; }

    /// <summary>What the recipient receives, in the transfer's own currency.</summary>
    [JsonPropertyName("payout")] public required DirectRechargePayout Payout { get; init; }

    /// <summary>The price the buyer paid before the extra fee and commission.</summary>
    [JsonPropertyName("price")] public required Money Price { get; init; }

    /// <summary>An extra fee the buyer paid; zero when none.</summary>
    [JsonPropertyName("extraFee")] public required Money ExtraFee { get; init; }

    /// <summary>The commission the buyer paid.</summary>
    [JsonPropertyName("commission")] public required Money Commission { get; init; }

    /// <summary>The whole amount the buyer paid.</summary>
    [JsonPropertyName("total")] public required Money Total { get; init; }

    /// <summary>Where the exchange is delivered.</summary>
    [JsonPropertyName("location")] public required OperatorExchangeLocation Location { get; init; }

    /// <summary>The recipient values; an optional value the buyer left out is empty.</summary>
    [JsonPropertyName("recipient")] public required IReadOnlyList<DirectRechargeRecipientValue> Recipient { get; init; }

    /// <summary>The note on the exchange.</summary>
    [JsonPropertyName("note")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }

    /// <summary>The delivery reference.</summary>
    [JsonPropertyName("referenceNumber")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ReferenceNumber { get; init; }

    /// <summary>When it was requested.</summary>
    [JsonPropertyName("requestedAt")] public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>When the exchange was delivered.</summary>
    [JsonPropertyName("completedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>How much of the payout was refunded so far; 0.000 when nothing was.</summary>
    [JsonPropertyName("refundedPayout")] public required string RefundedPayout { get; init; }

    /// <summary>The refunds this application asked for, newest first.</summary>
    [JsonPropertyName("refundRequests")] public required IReadOnlyList<OperatorRefundRequest> RefundRequests { get; init; }

    /// <summary>The note and the recipient are personal data and never reach a log through formatting.</summary>
    public override string ToString() => $"OperatorExchange {{ ExchangeId = {ExchangeId}, Number = {Number}, Status = {Status} }}";
}

/// <summary>Optional filters; cursors must be reused with the same filters.</summary>
public sealed record OperatorExchangesQuery
{
    /// <summary>Only exchanges on this transfer.</summary>
    [JsonPropertyName("transferId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? TransferId { get; init; }

    /// <summary>Only exchanges in this state.</summary>
    [JsonPropertyName("status")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public OperatorExchangeStatus? Status { get; init; }

    /// <summary>Start of the window by request date. A window holds at most 31 days; the default is the last 7.</summary>
    [JsonPropertyName("from")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? From { get; init; }

    /// <summary>End of the window by request date.</summary>
    [JsonPropertyName("to")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? To { get; init; }

    /// <summary>The previous page's cursor.</summary>
    [JsonPropertyName("cursor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Cursor { get; init; }

    /// <summary>1 to 100; 50 when omitted.</summary>
    [JsonPropertyName("pageSize")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PageSize { get; init; }
}

/// <summary>A refund to ask for. Persist it with its idempotency key before sending.</summary>
public sealed record RequestOperatorRefundRequest
{
    /// <summary>Full for the whole exchange. Partial is not generally available yet.</summary>
    [JsonPropertyName("type")] public required OperatorRefundType Type { get; init; }

    /// <summary>For a partial request only: the amount in the payout currency with exactly three decimals, such as 12.500.</summary>
    [JsonPropertyName("refundedPayout")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RefundedPayout { get; init; }

    /// <summary>Why, in 1 to 100 characters. Anis staff read it; the buyer never sees it.</summary>
    [JsonPropertyName("reason")] public required string Reason { get; init; }
}

/// <summary>A refund request Anis accepted for a decision. Nothing was refunded yet.</summary>
public sealed record OperatorRefundAccepted
{
    /// <summary>The exchange.</summary>
    [JsonPropertyName("exchangeId")] public required Guid ExchangeId { get; init; }

    /// <summary>The request id; repeating the same key and request returns the same one.</summary>
    [JsonPropertyName("requestId")] public required Guid RequestId { get; init; }

    /// <summary>The state of the exchange now.</summary>
    [JsonPropertyName("exchangeStatus")] public required OperatorExchangeStatus ExchangeStatus { get; init; }
}
