# Changelog

All notable changes to the `Anis.Partners` package. Versions follow [Semantic Versioning](https://semver.org).

## [2.4.0-beta.1] - 2026-12-30

A beta for testing: details may still change before 2.4.0. Bulk orders are not open in production yet; until they are, use a test environment. The new card icons may still come back as the older images in production.

### Added

- `Orders.CreateBulkAsync` and `Orders.ResumeBulkAsync`: buy 1 to 20 different cards, at most 100 cards in all, in one order on one invoice, all or nothing. The outcomes and the recovery rule are those of `CreateAsync`.
- `CreateBulkOrderRequest.TotalOf` adds the lines up exactly.
- `Order.Lines` on every answer to a bulk order; `CardId` and `Quantity` stay for an order of one card.
- `DirectRechargeRecipientField.IsRequired` says whether a create must carry a value; an optional field may be left out or sent empty.
- `DirectRecharge.ContactPhone`, `ReferenceNumber` and `PaymentFailureReason` on a full read, and `DirectRechargeSummary.Price`, `Commission`, `ExchangeRate` and `Note` on a list item. All of them are optional.
- `AnisApiException.RefusedLines` names each card that caused the refusal of a bulk order, with its own code.
- `AnisPartnersClientOptions.CardIcons`: ask Anis for the new card icons, as SVG or PNG: every `logo` of the catalogue, orders and owned cards is then the address of that icon. Without it nothing changes.

### Fixed

- Printing a `CreateDirectRechargeRequest` or a `DirectRecharge` no longer shows the contact phone or the note.

`IOrderOperations` has two new members: a class of your own that implements it, such as a test double, must add them.

## [2.3.0] - 2026-11-11

### Added

- `CreateDirectRechargeRequest.ContactPhone`: an optional phone the Anis exchanges team calls about the direct recharge (a Libyan mobile or an international number). When omitted, Anis uses the phone saved for the partner. It is part of the request's idempotency: the same `Idempotency-Key` with a different value is an `idempotency_conflict`.

## [2.2.0] - 2026-10-27

### Added

- Charge electricity meters and read receipts, tokens and refunds with safe recovery after an interrupted request.
- Quote Direct recharge, follow direct recharges and correct recipient details while a direct recharge is paused.
- Manage a webhook endpoint and request delivery again when a notification was missed.
- Verify notifications before reading their contents and keep recipient field errors available to the integration.
- Nine new public error codes (39 to 48) for meters, direct recharges and the webhook endpoint.
- `PublishedSigningKey.Purpose` exposes the purpose a key was published for (`answer` or `webhook`).

### Changed

- An `idempotency_conflict` on a meter charge or direct recharge create or resume now returns `…OutcomeUnknown`, never `…NotPlaced`: the original request may already have been accepted and charged. Read the operation by its id (`GetAsync`) before any new attempt.
- A meter charge that failed while its refund is still pending is no longer `MeterChargeFinal`: it stays `MeterChargeProcessing` carrying the read until the refund is `Refunded` or `NotCharged`.
- Reading a meter charge or direct recharge whose create was refused raises the typed `AnisApiException` for the recorded refusal (signed 409 or 422, `IsReplayed` true).

### Security

- Response verification now rejects a signing key that was published for another purpose than `answer` (a key with no purpose is still accepted); notifications require a key published for `webhook`.
- Key `notBefore` and `retiredAt` values are parsed as strict RFC 3339; an invalid value is reported as absent metadata and verification answers `KeyRejected` instead of a parser error.

## [2.1.0] - 2026-10-18

### Added

- Catalogue subcategories expose `CategoryType` (`local` or `international`), defaulting to unknown when absent or unrecognized.
- Catalogue cards expose category `Type` (`local` or `international`), defaulting to unknown when absent or unrecognized. Owned cards, reveals and orders are unchanged.

## [2.0.1] - 2026-10-13

### Fixed

- A wallet whose balance is below zero — while it uses allowed debt — can be read again. In 2.0.0, listing or reading such a wallet failed with an error. Amounts in Anis's answers may carry a leading minus sign (`-150.000`); `-0.000` reads as zero. Serializing a `Money` with a negative amount is allowed too, so a wallet in debt can be stored and written back.
- Prices you send are unchanged: an order still refuses a unit price that is not greater than zero, before anything is sent.
- Documentation: the money rule in the README; the live-certification note now says 2.x.

## [2.0.0] - 2026-10-13

### Breaking changes

**1.x is deprecated — upgrade.** This release requires the v2 gateway contract; there are no compatibility aliases.

- Signed answers require `tag="anis-response-v2"` and cover the request's raw `Signature` immediately after
  `Signature-Input`, both with `;req`. Other profiles are rejected as `ProfileUnexpected`.
- The response key document uses `PublishedSigningKey` with `Status`, `NotBefore` and `RetiredAt`, plus `Revoked`.
  Compromised keys and signatures after retirement are refused as `KeyCompromised` and `KeyRetired`.
- Any published response key (active, next or retired) refuses a signature created before its `NotBefore` (`KeyNotYetValid`).
- `SigningKeyCacheDuration` defaults to 5 minutes and may not exceed 5 minutes
  (`AnisPartnersClientOptions.MaxSigningKeyCacheDuration`); `HttpSigningKeySource` refuses a longer duration.
- An unknown response key version re-fetches the key document at most once per 30 seconds per key source,
  failed fetches included; callers waiting on one fetch share it.
- Documentation: retired keys stay published for 90 days after retirement.
- Owned-card paths use `/owned-cards`. `MaskedCard.SoldCardId` and `OperationId` replace the old identifiers;
  `FaceValue` and `Subcategory` belong to `CardSummary`, alongside `Logo` and `Category`. Reveals and order
  `SoldCards` share the full `RevealedCredential` shape, including invoice, product and purchase details.
- Catalogue cards carry `Logo` and `Category`; subcategory lists carry `Description`. Wallet currency is
  `Balance.Currency`. One `Money` type reads and writes nonnegative amounts at scale three and uppercase currency codes.
- Empty strings and empty localized text are omitted when serialized. Catalogue quantity bounds are 1 and 100.

### Added

- Recognise `spending_limit_exceeded` (HTTP 429): a spending-capped order is not placed and is reported as
  `LimitExceededException` with the `Retry-After` delay until the spending window ends.
- `Access.SuspendApplicationAsync(reason)` and `Access.RevokeKeyAsync(keyId, reason)`: signed nonce mutations
  with a trimmed JSON reason, no idempotency key and no required scope. Resumption stays staff-only.
- `Catalogue.GetCardAsync(walletId, cardId)` for a single wallet-priced catalogue card.
- `PartnerErrorCode.KeyNotRevocable` for the signed 409 refusal of a retired key.
- Manifest-aware vector inventory checks and support for `request.signature` and all v2 rejection reasons.
- Package version and request user agent are 2.0.0. The conformance response JSON is regenerated by the orchestrator.

## [1.4.0] - 2026-10-07

Anis now signs only the answers that move money, deliver card codes or establish a key, plus the signature self-check.
The information reads are answered unsigned, and the SDK stops verifying them. Every request is still signed exactly
as before, and no public type or member changed.

- **Changed:** the answers of `Profile.GetAsync`, `Wallets.ListAsync` / `ListPageAsync` / `GetAsync`, the four
  `Catalogue` reads and `OwnedCards.ListAsync` / `ListPageAsync` / `GetAsync` — success and refusal — are returned
  as they arrive, without verification. They carry `Content-Digest` and `X-Request-Id` but no `Signature`; the SDK
  does not check the digest either, because a digest nothing signs proves nothing. These calls no longer fetch Anis's
  published key document, so they keep working while it cannot be reached.
- **Unchanged:** every answer of an order (create, resume and read), a reveal (one card or an invoice), the four
  enrolment routes and the signature self-check is verified as before, and one that arrives with no signature is
  still discarded (`SignatureMissing`).
- **How it is decided:** per route, in the SDK's route table, never from what an answer carries. A signature that
  turns up on an information read is not checked; a signed route's answer without one is never let through.
- **Effect on your code:** none to compile. An `UnverifiableResponseException` can no longer come from the
  information reads, so their refusals always arrive as `AnisApiException`.
- **Effect on telemetry:** `anis.partners.response.verification.failures`, log event 1003 and
  `error.type=unverifiable` now come only from the signed routes. The first `signing_keys.fetches` happens at the
  first signed answer, not the first call.
- **Upgrade:** 1.3.0 and earlier verify every answer, so they discard the unsigned information answers as
  `SignatureMissing`. 1.4.0 works against a gateway that still signs them too: those signatures are simply not
  checked.

## [1.3.0] - 2026-10-05

Enrolment now ends with a phone call in which you read a short safety code, instead of sending a fingerprint, and the
SDK checks that Anis holds the key you submitted.

- **Added:** `EnrollmentKeyResult.SafetyCode` — the 16-character code (`XXXX-XXXX-XXXX-XXXX`) derived from your key's
  fingerprint. Anis staff phone your technical contact and ask you to read it before your key goes live. The SDK
  derives it from the thumbprint it has just verified against your own key.
- **Added:** `KeyThumbprint.Compute(PartnerJwk)` — the RFC 7638 thumbprint of a P-256 public key — and
  `SafetyCode.FromThumbprint(string)`.
- **Added:** `EnrollmentKeyMismatchException`. `AnisEnrollmentClient.SubmitKeyAsync` computes the thumbprint of the key
  you send and compares it with the one Anis answers with; if they differ it throws and returns no result, so no
  possession proof is built on a key you did not submit. Ask Anis staff to restart the enrollment.
- **Changed:** `SubmitKeyAsync` throws an `ArgumentException`, before sending anything, for a public JWK that is not
  a complete P-256 key (it used to leave that to Anis, which refused it with `key_proof_invalid`).
- **Changed:** you no longer send anyone your key's fingerprint. The enrolment guide, the security notes and the
  sample describe the phone call instead.

## [1.2.0] - 2026-10-04

More of what Anis knows about a card and an order now reaches your code. Every addition is optional, so nothing
you have written stops compiling or changes behaviour.

- **Added:** `CatalogueSubcategory.Disclaimer` — Anis's note for buyers of that subcategory's cards. Show it to
  your end customer before they buy.
- **Added:** `CatalogueCard.MinimumQuantity` and `MaximumQuantity` — the fewest and most of a card one order may
  carry. Check them before you order; a quantity outside them is refused.
- **Added:** `Order.ExternalReference` — your own reference, returned on every answer for the order, so a lookup or a
  replay tells you which of your sales it was.
- **Added:** `Order.FailureCode` — why an order you looked up failed (the refusal code Anis recorded). Only a lookup
  of a failed order carries it.
- **Added:** `Order.CodesWithheld` — Anis says in so many words that the order was paid but its codes were withheld.
  Do not buy it again; write to support@anis.ly. `OrderCompleted.CodesWithheld` is now true when Anis says so **or**
  when the answer carries no credentials, so the 1.1.0 behaviour still holds for answers without the flag.
- **Added:** `RevealedCredential.ExpiryDate` — the last day the card can be used; tell your end customer. On a reveal
  (single card or whole invoice) the credential also carries `InvoiceId`, `Card` and `PurchasedAt`.
- **Added:** on `MaskedCard`: `UnitPrice` (what one card cost), `ExpiryDate`, `InvoiceNumber` (the number printed
  on the invoice; quote it to support), `FaceValue` and `Subcategory` (new `MaskedCardSubcategory`).
- **Changed (meaning):** `MaskedCard.CredentialAvailable` is now true only when a reveal would release a code; a
  refunded card reads false.
- The SDK adds no validation of its own for the quantity limits; it only reports them.

## [1.1.0] - 2026-10-03

An order refused for its rate or for its access is no longer reported as "nothing was bought".

- **Changed:** `Orders.CreateAsync` now returns `OrderOutcomeUnknown` (resume with the same operation id) instead
  of `OrderNotPlaced` when Anis answers `rate_limited` (429). `SuggestedDelay` is the signed `Retry-After`, or
  5 seconds when there is none, and `Cause` is the `RateLimitedException`. `ResumeAsync` already returned `OrderOutcomeUnknown` here.
- **Why:** a first attempt refused for its rate placed nothing, but the SDK cannot tell a first attempt from a copy
  of an earlier one: a retry handler in your host (for example an Aspire or Polly pipeline outside the SDK) may have
  resent a create whose first attempt is still selling, and a create may reuse an id whose earlier attempt timed out.
  Placing a new order under a new id after such a 429 could buy the cards twice. Resuming the same id is always safe.
- **Effect on your code:** the two result types are unchanged, so nothing stops compiling. If you branch on
  `OrderNotPlaced` to retry with a new id after a rate limit, resume the same id instead. The other refusals this
  release reclassifies are listed below; `OrderRefusalOutcome` of `RateLimitedException` is now `Unknown`.
- **Effect on telemetry:** each rate-limited create now counts as an `unknown` order outcome (the
  `Anis.Partners.Sdk` order-outcome metric, tagged `error.type=rate_limited`) and writes the Warning log that
  every unknown outcome writes. An alarm on unknown outcomes will therefore also count rate limits.
- Docs and doc comments corrected to match: an order's rate limit is a resume, never a new id.
- **Documented:** `OrderCompleted.Credentials` can be empty. Anis now answers an order that was placed and paid,
  but whose codes cannot be released (a card invalidated or refunded), as completed with its codes withheld,
  instead of a refusal. The order is complete: do not buy it again. No code change in the SDK; a test pins it.
- **Changed:** on an order, `invalid_credentials` (401), `insufficient_scope` (403) and `wallet_not_granted` (404) —
  and the reserved `signature_expired` — now return `OrderOutcomeUnknown` from `CreateAsync` too, with `SuggestedDelay`
  of 60 seconds unless Anis sends a
  `Retry-After` (`ResumeAsync` returns the same, with the same delay). Each is decided before the order is looked
  up, and staff can withdraw a key, a permission or a wallet grant while an earlier attempt with the same id is
  selling. Restore access, then resume the same id. A refusal marked `Idempotency-Replayed` is still `OrderNotPlaced`.
  **Effect on your code:** if you place a new order under a new id after these refusals, resume the same id
  instead. **Effect on telemetry:** each such create counts as an `unknown` order outcome (`error.type` is the code).
- **Added:** `EnrollmentStatus.KeyExpiresAt` — the date your active key stops working. Ask for a replacement weeks
  before it.
- **Added:** `OrderCompleted.CodesWithheld` — true when the order completed and was paid but Anis released no
  codes. Do not buy it again; the withheld cards cannot be revealed; write to support@anis.ly.
- **Changed:** `Orders.CreateAsync` and `ResumeAsync` throw `ArgumentOutOfRangeException` for a unit price that is
  not greater than zero, before anything is sent (it used to come back as `validation_failed` and spend the id).
- **Removed:** `EnrollmentKeyRequest.Cidrs`. Anis never used the proposed networks; tell Anis staff your calling
  networks when you ask for access. Code that sets it no longer compiles; delete the line.
- **Added:** `PartnerErrorCode.MalformedSignedRequest` (`malformed_signed_request`, 400): a signed request that was
  badly built — a missing or unreadable signature header, signed parts not in the route's order, or a
  `Content-Digest` that does not describe the body — is no longer answered as `invalid_credentials`. It arrives as
  the base `AnisApiException`; on an order it is `OrderOutcomeUnknown` with `SuggestedDelay` of 60 seconds (with the
  SDK only something rewriting the request on its way causes it, and that may have been a resend): fix it, then
  resume the same id. Released `PartnerErrorCode` numbers are unchanged; the new member is 37.
- **Changed:** the error descriptions (`PartnerErrorCode` IntelliSense) are regenerated from the current catalogue:
  `key_duplicate`, `insufficient_scope`, `operation_processing`, `source_ip_not_allowed` and `validation_failed` (the
  ways the request itself is refused: body over 64 KB, chunked body, headers over 32 KB, …) now say what to do, and
  `signature_expired` / `invalid_content_digest` say they are reserved.
- **Docs:** the signature troubleshooting steps follow what the self-check answers; the clock limits are stated
  exactly (about 30 seconds fast or 60 seconds slow).

## [1.0.0] - 2026-09-28

The first stable release. Unchanged from `1.0.0-preview.1` except for the version.

- Every request signed with RFC 9421 HTTP Message Signatures over P-256/SHA-256, the body bound with an
  RFC 9530 `Content-Digest`; any key custody through `IRequestSigner`, and `EcdsaP256Signer` for a PEM file.
- Every response verified against Anis's published signing keys before it is returned; anything that cannot
  be verified is discarded and raised as `UnverifiableResponseException`.
- All 19 public routes: profile, wallets, catalogue, owned cards and reveals, orders, order status and the
  signature self-check, with cursor paging followed for you.
- Orders that cannot be placed twice: the operation id is the idempotency key, a repeat returns the recorded
  outcome, and an unknown outcome is resumed with the same id.
- Key enrolment through `AnisEnrollmentClient`: submit the public key and prove possession of the private key.
- Typed refusals for every public error code, with the retry guidance each one carries.
- Logs, traces and metrics under `Anis.Partners.Sdk`, with no secret in any of them.
- Targets .NET 8 and .NET 10.
