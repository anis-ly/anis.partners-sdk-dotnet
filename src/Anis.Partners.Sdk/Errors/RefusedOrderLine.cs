using System.Text.Json;

namespace Anis.Partners.Sdk.Errors;

/// <summary>One card that caused the refusal of a bulk order.</summary>
/// <param name="CardId">The card, as you sent it in the line.</param>
/// <param name="Code">Why this card was refused. Lines of one order can be refused for different reasons.</param>
/// <param name="RawCode">The code exactly as sent, including one this SDK version does not know.</param>
public sealed record RefusedOrderLine(Guid CardId, PartnerErrorCode Code, string RawCode)
{
    // Lenient on purpose: a refusal that cannot name its cards is still the refusal, never a failed call.
    internal static IReadOnlyList<RefusedOrderLine> Read(JsonElement? extensions)
    {
        if (extensions is not { ValueKind: JsonValueKind.Object } members
            || !members.TryGetProperty("lines", out var lines)
            || lines.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        var refused = new List<RefusedOrderLine>();

        foreach (var line in lines.EnumerateArray())
        {
            if (line.ValueKind is JsonValueKind.Object
                && line.TryGetProperty("cardId", out var cardId)
                && cardId.ValueKind is JsonValueKind.String
                && cardId.TryGetGuid(out var id)
                && line.TryGetProperty("code", out var code)
                && code.ValueKind is JsonValueKind.String)
            {
                refused.Add(new RefusedOrderLine(id, PartnerErrorCodes.Parse(code.GetString()), code.GetString()!));
            }
        }

        return refused;
    }
}
