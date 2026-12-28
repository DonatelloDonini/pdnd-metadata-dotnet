<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-dark.svg">
    <img src="assets/logo.svg" alt="Pdnd.Metadata" width="96">
  </picture>
</p>

<h1 align="center">Pdnd.Metadata</h1>

<p align="center">
  PDND request metadata extraction for .NET services.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/Pdnd.Metadata"><img alt="NuGet" src="https://img.shields.io/nuget/v/Pdnd.Metadata?style=flat-square"></a>
  <a href="https://www.nuget.org/packages/Pdnd.Metadata"><img alt="Downloads" src="https://img.shields.io/nuget/dt/Pdnd.Metadata?style=flat-square"></a>
  <a href="https://github.com/italia/pdnd-metadata-dotnet/actions/workflows/ci.yml"><img alt="CI" src="https://img.shields.io/github/actions/workflow/status/italia/pdnd-metadata-dotnet/ci.yml?branch=main&label=CI&style=flat-square"></a>
  <a href="https://github.com/italia/pdnd-metadata-dotnet/actions/workflows/codeql.yml"><img alt="CodeQL" src="https://img.shields.io/github/actions/workflow/status/italia/pdnd-metadata-dotnet/codeql.yml?branch=main&label=CodeQL&style=flat-square"></a>
  <a href="https://scorecard.dev/viewer/?uri=github.com/italia/pdnd-metadata-dotnet"><img alt="OpenSSF Scorecard" src="https://img.shields.io/ossf-scorecard/github.com/italia/pdnd-metadata-dotnet?label=OpenSSF%20Scorecard&style=flat-square"></a>
  <a href="https://opensource.org/licenses/MIT"><img alt="MIT License" src="https://img.shields.io/badge/License-MIT-yellow.svg?style=flat-square"></a>
</p>

<p align="center">
  <a href="README.md">Italiano</a> · <b>English</b>
</p>

---

Every request that reaches an e-service published on PDND carries a voucher and, often, a tracking
evidence token, a DPoP proof, a body digest, and an integrity signature. Finding out who is calling
and for which purpose, and tracing that call in the logs, means reading and decoding all of them.

Pdnd.Metadata does this for you and collects the result in a snapshot with stable key names. The
names are defined in a separate specification, so two services in the same organisation record the
same information in the same way.

## In practice

```csharp
var md = accessor.Current;

md.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId);   // "69e2865e-..." consumer organization
md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId);    // "1b361d49-..." purpose
md.GetFirstValue(PdndMetadataKeys.PdndVoucherEserviceId);   // "b8c6d7ad-..." e-service
md.GetFirstValue(PdndMetadataKeys.CorrelationId);           // "b7c1..."
```

## Contents

- [Where it sits](#where-it-sits)
- [Boundaries](#boundaries)
- [Packages](#packages)
- [Usage](#usage)
- [Configuration](#configuration)
- [Extracted metadata](#extracted-metadata)
- [Security](#security)
- [Performance and robustness](#performance-and-robustness)
- [Observability](#observability)
- [Specification and conformance vectors](#specification-and-conformance-vectors)
- [Compatibility](#compatibility)
- [Regulatory references](#regulatory-references)
- [Official PDND documentation](#official-pdnd-documentation)
- [Contributing](#contributing)
- [Support and reporting](#support-and-reporting)
- [License](#license)

## Where it sits

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/architecture-dark.svg">
    <img src="assets/diagrams/architecture.svg" alt="Architectural placement">
  </picture>
</p>

The middleware runs inside the provider service, after the reverse proxy and authentication and
before authorization. It only reads: it does not decide whether to trust the caller, and it never
rejects a request.

## Boundaries

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/pipeline-dark.svg">
    <img src="assets/diagrams/pipeline.svg" alt="Extraction pipeline">
  </picture>
</p>

The library reads and normalizes data. It does not verify that the data is authentic.

| Does | Does not |
| --- | --- |
| Decode vouchers (`Bearer` and `DPoP`), tracking evidence, and DPoP proofs | Verify JWS signatures |
| Report the voucher `cnf.jkt` and the proof `ath` | Verify the binding between voucher and DPoP proof |
| Normalize `Digest` and `Content-Digest` | Compare the digest against the actual body |
| Read `Agid-JWT-Signature` claims | Check that signed headers match those received |
| Report correlation and tracing identifiers | Detect replayed or expired tokens |
| Limit how much data is kept | Grant or deny access |

Validating vouchers and tokens is the job of your authentication layer, a gateway, or dedicated
middleware. This library alone gives you no security guarantee.

## Packages

| Package | Contents |
| --- | --- |
| `Pdnd.Metadata` | Extraction pipeline, independent of any web framework |
| `Pdnd.Metadata.AspNetCore` | Middleware, service registration, accessor, and binding for controllers and Minimal APIs |
| `Pdnd.Metadata.Diagnostics` | Trace tags and metrics that work with OpenTelemetry |

All three target `net8.0` and `net10.0`.

```bash
dotnet add package Pdnd.Metadata.AspNetCore
```

## Usage

### Service registration

Start by registering the services. The defaults suit most cases: only the headers on the allow list
are kept, and the list already covers tracing, correlation, `Forwarded`, and `X-Forwarded-For`. Add
any others you need.

```csharp
builder.Services.AddPdndMetadata(options =>
{
    options.HeaderAllowList.Add("X-Requesting-Office");   // an application header worth keeping

    options.PathExclusions.Add("/health");
    options.PathExclusions.Add("/metrics");
});
```

### Middleware

Then add the middleware, before the endpoints. Order matters in two cases:

- it must come after `UseAuthentication()`, otherwise the `claim.*` keys stay empty;
- if `UseForwardedHeaders()` runs before the middleware, the client address moves from
  `X-Forwarded-For` to `net.remote_ip`, and `net.forwarded_for` holds only the addresses that
  remain, if any.

```csharp
app.UseAuthentication();
app.UsePdndMetadata();
app.UseAuthorization();
```

### Reading the metadata

In a controller, read the metadata through the accessor:

```csharp
[HttpGet("/resource")]
public IActionResult Get([FromServices] IPdndMetadataAccessor accessor)
{
    var md = accessor.Current;

    return Ok(new
    {
        consumer = md?.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId),
        purpose = md?.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId)
    });
}
```

In a Minimal API, declare a parameter:

```csharp
app.MapGet("/resource", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    return Results.Ok(new
    {
        purpose = md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId),
        dpopMethod = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtm)
    });
});
```

`Snapshot()` returns all the metadata at once. Every call makes a full copy, so call it once and
reuse the result.

A complete application, with ready-to-send requests, is in
[`samples/Pdnd.Metadata.SampleApi`](samples/Pdnd.Metadata.SampleApi).

## Configuration

Options are set with `AddPdndMetadata()`, as in the example [above](#service-registration).

### Headers and paths

| Option | Default | Effect |
| --- | --- | --- |
| `CaptureAllHeaders` | `false` | Keep every header except those on the deny list |
| `HeaderAllowList` | minimal set | Headers kept when `CaptureAllHeaders` is off |
| `HeaderDenyList` | known credentials | Headers that are never kept |
| `PathExclusions` | empty | Paths excluded from extraction. Whole segments are compared: `/health` does not exclude `/healthcare` |

### Limits

| Option | Default | Effect |
| --- | --- | --- |
| `MaxHeaderCount` | `64` | Maximum number of headers kept |
| `MaxHeaderValuesPerName` | `10` | Maximum values per header name |
| `MaxValueLength` | `2048` | Maximum length of a value; longer values are truncated |
| `MaxTokenLength` | `16384` | Maximum length of a token; longer tokens are ignored |

### Retained data

| Option | Default | Effect |
| --- | --- | --- |
| `CapturePath` | `true` | Store `http.path` and `pdnd.dpop.htu`; turn off if the path contains personal data |
| `CaptureQueryString` | `true` | Store `http.query`; turn off if the query string contains personal data |
| `CaptureRawTrackingEvidenceHeader`, `CaptureRawDpopHeader`, `CaptureRawSignatureHeader` | `false` | Keep the original signed tokens; not recommended in production |
| `CaptureRawDigestHeader` | `true` | Keep the original `Digest` and `Content-Digest`, which are not credentials |

### Decoding

| Option | Default | Effect |
| --- | --- | --- |
| `Parse*`, `PromoteTracingHeaders`, `NormalizeForwardedHeaders` | `true` | Turn on the individual decoding steps, each independent of the others |

### Diagnostics

`Pdnd.Metadata.Diagnostics` options are set with `AddPdndDiagnostics()`.

| Option | Default | Effect |
| --- | --- | --- |
| `IncludeConsumerDimensions` | `true` | Break the counter down by consumer, purpose, and client |
| `MaxDistinctValuesPerDimension` | `100` | Maximum number of different values per dimension; the rest go under `other` |

## Extracted metadata

Keys are grouped by prefix:

| Prefix | Source |
| --- | --- |
| `http.*`, `net.*` | Method, scheme, host, path, query string, addresses, ports, and proxy chain |
| `security.*` | HTTPS, mTLS (certificate thumbprint only), TLS and HTTP protocol |
| `claim.*` | Claims of the authenticated user, after `UseAuthentication()` |
| `trace.*`, `correlation.id` | W3C Trace Context and request identifiers |
| `pdnd.voucher.*` | Voucher claims: `client_id`, `purposeId`, `consumerId`, `producerId`, `eserviceId`, `descriptorId`, `cnf.jkt`, `digest`; for asynchronous exchanges also `interactionId`, `scope`, `urlCallback` |
| `pdnd.trackingEvidence.*` | `Agid-JWT-TrackingEvidence` claims, including the audit data `userID`, `userLocation`, `LoA` |
| `pdnd.dpop.*` | DPoP proof, including `htm`, `htu`, and `ath` |
| `pdnd.digest.*`, `pdnd.content_digest.*` | Body digest, legacy and RFC 9530 formats |
| `pdnd.signature.*` | `Agid-JWT-Signature` claims, including the signed headers |
| `http.header.*` | Original value of the headers the configuration allows |
| `metadata.truncated` | Present when headers were dropped because `MaxHeaderCount` was reached |

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/keyspace-dark.svg">
    <img src="assets/diagrams/keyspace.svg" alt="Canonical key namespace">
  </picture>
</p>

The full list, with the source claim for every key, is in
[`spec/PDND_METADATA_SCHEMA.md`](spec/PDND_METADATA_SCHEMA.md).

Claim names follow the examples in the PDND operating manual. Current vouchers identify the
consumer organization with `consumerId`; `pdnd.voucher.organizationId` remains available for tokens
that still carry it, but should not be used as the caller's identity. Likewise, the tracking
evidence header is named `Agid-JWT-TrackingEvidence`; the hyphenated `Agid-JWT-Tracking-Evidence`
is accepted for compatibility only.

## Security

The library handles sensitive data, so it follows three rules.

**The `Authorization` header is never stored.** The voucher is decoded to read its claims, but the
token itself appears under no key.

**Only headers on the allow list are kept.** `CaptureAllHeaders` is off, because keeping every header would
also keep credentials whose names the library cannot know. If you turn it on, the deny list still
excludes `Authorization`, `Proxy-Authorization`, `Cookie`, `X-Api-Key`, and other common names.

**Signed tokens are not kept.** Only the claims of the tracking evidence, the DPoP proof, and
`Agid-JWT-Signature` are stored. The original token is kept only if you ask for it with the
`CaptureRaw*` options.

A header that is missing, malformed, or too large is simply ignored: a parsing error never fails the
request.

Finally, `Forwarded` and `X-Forwarded-For` can be trusted only when a reverse proxy or gateway you
trust sets them. Otherwise the caller can write anything there, so do not use them to identify it.

### Personal data in the URL

A request URL can contain personal data. This is the case, for example, for e-services of public
administrations and public service operators that concern people registered in ANPR or AIRE: under
[Annex 7 of the PDND guidelines](https://www.agid.gov.it/sites/agid/files/2026-11/Linee_guida_PDND_v2_allegato_7.pdf),
they must receive the ID ANPR in the path or the query string.

The library stores the path and the query string in `http.path` and `http.query`, and the URL also
appears in the `htu` claim of the DPoP proof. If your URLs contain personal data, you can leave them
out:

```csharp
builder.Services.AddPdndMetadata(o =>
{
    o.CapturePath = false;        // http.path and pdnd.dpop.htu
    o.CaptureQueryString = false; // http.query
});
```

The options apply to the snapshot only. ASP.NET Core may also write the URL to its own logs and
traces, which need separate configuration. The audit claims `pdnd.trackingEvidence.userID` and
`pdnd.trackingEvidence.userLocation` are personal data too.

## Performance and robustness

The library runs on every request, so it has to be light and must never cause problems for the
application that uses it.

- **It does not block.** It works entirely in memory, with no disk access, network calls, or waiting.
  The extractor has no shared state and can serve many requests at the same time.
- **It does not fail requests.** If extraction throws, the configuration is invalid, or a logger or
  metrics exporter breaks, the request still proceeds, at worst with an empty snapshot. If you forget
  `AddPdndMetadata()`, the default settings apply and a warning is logged. Exceptions from your own
  endpoints are left alone.
- **It costs little.** A full PDND request, with voucher, DPoP proof, tracking evidence, signature,
  and digest, takes a few tens of microseconds and a few tens of KB of memory. `MaxValueLength`,
  `MaxTokenLength`, and `MaxHeaderCount` keep that cost from growing out of control.
- **It withstands hostile input.** Tokens that are too long are ignored without being decoded, and
  rejecting a malformed one takes a few tens of microseconds at most.
- **It can be skipped where it is not needed.** `PathExclusions` skips extraction for paths such as
  health checks and metrics, and each decoding step can be turned off on its own.

## Observability

`Pdnd.Metadata.Diagnostics` adds the main PDND metadata to your traces and counts requests by
consumer. It uses `Activity` and `Meter`, which are part of .NET, so it works with OpenTelemetry
without depending on its packages.

Tags are added to the `Activity` that ASP.NET Core creates for each request. To see them in your
traces, enable the OpenTelemetry ASP.NET Core instrumentation; there is no need for
`AddSource(PdndInstrumentation.ActivitySourceName)`.

```bash
dotnet add package Pdnd.Metadata.Diagnostics
```

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddAspNetCoreInstrumentation())
    .WithMetrics(m => m.AddMeter(PdndInstrumentation.MeterName));

app.UsePdndMetadata();
app.UsePdndDiagnostics();
```

The `pdnd.requests` counter breaks requests down by consumer organization (`consumerId`, or
`organizationId` in older tokens), purpose (`purposeId`), and client (`client_id`). Identifiers that
change on every request, such as `jti`, appear only in traces.

These values come from a voucher that has not been verified yet, so a caller can make them up. To
keep metrics from growing without limit, each dimension accepts at most
`MaxDistinctValuesPerDimension` different values (`100` by default) and groups the rest under
`other`.

There is one caveat: the limit fills up with the first values received and resets only on restart.
Someone sending many forged identifiers right after startup would therefore push genuine consumers
into `other`. If vouchers are not validated before they reach the service, for example by a gateway,
consider raising the limit or turning the dimensions off.

```csharp
builder.Services.AddPdndDiagnostics(o =>
{
    o.MaxDistinctValuesPerDimension = 500;
    // o.IncludeConsumerDimensions = false;
});
```

## Specification and conformance vectors

The [`spec/`](spec/) directory defines the keys and holds a set of conformance vectors: examples of
inbound headers, each with the keys expected from them and the keys that must not appear. The format
does not depend on any language, so you can use them to check another implementation too.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/diagrams/conformance-dark.svg">
    <img src="assets/diagrams/conformance.svg" alt="Conformance model">
  </picture>
</p>

The vectors are run by this library's tests and by a second implementation in Python, written from
the specification alone. It is not meant for use: it is there to check that the specification is
complete and unambiguous.

The most useful group is `adversarial`, which collects the cases that are easy to get wrong: tokens
with four segments, Base64 characters instead of Base64Url, invalid UTF-8 sequences, and tokens with
`alg: none`.

## Compatibility

**From 1.x to 2.0.0.** There are two breaking changes: `CaptureAllHeaders` is now off by default, and
the `Snapshot()` method replaces the `Items` property, which stays available as obsolete until 3.0.0.

**From 2.0.0 to 2.1.0.** In the `pdnd.requests` counter, the consumer organization is identified by
`pdnd.voucher.consumerId` instead of `pdnd.voucher.organizationId`, a claim that current vouchers do
not contain. Dashboards that use the old name must be updated.

**From 2.1.0 to 2.2.0.** No breaking API change, and the defaults stay the same. When the payload of a token cannot be
read, the keys taken from its header, such as `pdnd.voucher.alg`, are no longer produced either.

Details are in the [changelog](CHANGELOG.md).

## Regulatory references

The library reflects the rules and specifications in force on **28 December 2026**, the date of the
last review.

| Reference | Version considered | What it affects in the library |
| --- | --- | --- |
| [Technical interoperability guidelines, security patterns](https://www.agid.gov.it/sites/agid/files/2024-07/Linee_guida_interoperabilit%C3%A0PA_All2_Pattern_sicurezza.pdf) | 1.1, AgID Determination 128 of 23 May 2023 | `Agid-JWT-Signature`, `Digest`, and tracking evidence (`INTEGRITY_REST_01/02`, `AUDIT_REST_01/02`) |
| [PDND infrastructure guidelines](https://www.agid.gov.it/sites/agid/files/2025-06/Linee_guida_Infrastruttura_Interoperabilit%C3%A0_PDND_v2_maggio_2025.pdf) | 2.0, AgID Determination 98 of 19 June 2025 | Vouchers and asynchronous exchanges with callback |
| [PDND guidelines, Annex 7](https://www.agid.gov.it/sites/agid/files/2026-11/Linee_guida_PDND_v2_allegato_7.pdf) | AgID Determination 176 of 23 November 2026 | ID ANPR in the URL: `CapturePath` and `CaptureQueryString` options |
| [PDND Interoperability](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/altre-informazioni/changelog/changelog-2026) | 2.25.0 of 2 December 2026 | Claims of Bearer, DPoP, and asynchronous exchange vouchers |

The table only states which versions were reviewed: using the library does not in itself make a
service compliant. If you notice an update that is not covered yet, please open an issue.

## Official PDND documentation

- [PDND Interoperability guides](https://developer.pagopa.it/pdnd-interoperabilita/guides)
- [Using vouchers](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/riferimenti-tecnici/utilizzare-i-voucher)
- [DPoP reference](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/riferimenti-tecnici/utilizzare-i-voucher/approfondimento-su-dpop)
- [Verifying a DPoP voucher (provider)](https://developer.pagopa.it/it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/tutorial/tutorial-per-lerogatore/come-verificare-la-validita-di-un-voucher-dpop)
- [Voucher with additional information (AUDIT_REST_02)](https://developer.pagopa.it/it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/tutorial/tutorial-per-il-fruitore/come-richiedere-un-voucher-bearer-per-le-api-di-un-erogatore-con-informazioni-aggiuntive)
- [Asynchronous data exchanges](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-pdnd-interoperabilita/v1.0/riferimenti-tecnici/e-service/scambi-di-dati-asincroni)
- [Tracing operating manual](https://developer.pagopa.it/pdnd-interoperabilita/guides/manuale-operativo-tracing)
- [AgID technical interoperability guidelines](https://www.agid.gov.it/it/argomenti/interoperabilita)

## Contributing

Contributions are welcome. Fork the repository, branch from `develop`, and open a pull request against
`develop`. Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/). Run
the tests before submitting:

```bash
dotnet test --solution Pdnd.Metadata.slnx
```

The most useful contribution is a new conformance vector. If a real integration gave you a token shape
that is not covered yet, propose it with the values replaced by made-up ones, especially if this
library handles it badly. See [CONTRIBUTING.md](CONTRIBUTING.md) for the rest.

## Support and reporting

- **Bugs and proposals:** open an [issue](https://github.com/italia/pdnd-metadata-dotnet/issues).
- **Vulnerabilities:** follow the [security policy](SECURITY.md); do not open a public issue.
- **Anything else:** francesco.delre[at]protonmail.com.

## Author

| [![Francesco Del Re](https://github.com/engineering87.png?size=100)](https://github.com/engineering87) |
| ------------------------------------------------------------------------------------------------------ |
| **Francesco Del Re** |
| Author & Maintainer |

## License

Distributed under the MIT license. See [LICENSE](LICENSE).
