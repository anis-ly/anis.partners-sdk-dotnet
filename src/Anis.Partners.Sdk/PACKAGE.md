# Anis.Partners

> **Beta.** 2.4.0-beta.1 is a test version and may still change. For live integrations use the stable **2.3.0**. Its new features
> work only where Anis has opened them: bulk orders are not open in production yet, and the new card icons may still
> come back as the older images there. See the [changelog](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/v2.4.0-beta.1/CHANGELOG.md).

Version **2.4.0-beta.1**. **1.x is deprecated — upgrade.**

The .NET client for the Anis Partner API, for **.NET 8** and **.NET 10**.

Every request is signed (RFC 9421 over P-256), every answer Anis signs — orders, card reveals, access stops, enrolment and the
signature self-check — is verified before you see it, and the operations are typed. Ordering, idempotent retry, one-time card codes and recovery after a timeout are
shaped so they cannot go wrong quietly.

Version 2.2 adds electricity meter charges, direct recharges, webhook endpoint management and a standalone verifier for the
notifications Anis sends to you.

```bash
dotnet add package Anis.Partners --version 2.4.0-beta.1
```

```csharp
builder.Services
    .AddAnisPartners(builder.Configuration.GetSection("AnisPartners"))
    .WithSigner(EcdsaP256Signer.FromPemFile("/secure/partner-key.pem", keyId));
```

```json
{
  "AnisPartners": {
    "Authority": "https://<the address Anis gave you>",
    "SignatureLifetime": "00:01:00",
    "AcceptLanguage": "English"
  }
}
```

Then inject `IAnisPartnersClient` and call it:

```csharp
var profile = await client.Profile.GetAsync(cancellationToken);
var card = await client.Catalogue.GetCardAsync(walletId, cardId, cancellationToken);
```

## Documentation

- [Getting started, enrolment and your first call](https://developers.anis.ly/sdks/dotnet)
- [Orders and recovery](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/docs/orders-and-recovery.md) — read this before you take money
- [Errors](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/docs/errors.md)
- [Webhooks](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/docs/webhooks.md) — verify notifications before reading them
- [Security and key custody](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/docs/security.md)
- [Observability](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/docs/observability.md)
- [A working sample for every route](https://github.com/anis-ly/anis.partners-sdk-dotnet/tree/main/samples/Anis.Partners.Sample.Console)
- [Changelog](https://github.com/anis-ly/anis.partners-sdk-dotnet/blob/main/CHANGELOG.md)
