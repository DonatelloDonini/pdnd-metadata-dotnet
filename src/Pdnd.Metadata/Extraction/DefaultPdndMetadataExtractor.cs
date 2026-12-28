// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Security.Claims;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Extraction.Pdnd;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;

namespace Pdnd.Metadata.Extraction;

/// <summary>
/// Default implementation that captures headers, connection details, trace hints,
/// and (optionally) PDND-specific tokens/headers (best-effort, fail-soft).
/// </summary>
public sealed class DefaultPdndMetadataExtractor : IPdndMetadataExtractor
{
    private const string SecurityPrefix = "security.";
    private const string ClaimPrefix = "claim.";

    private static readonly (string Hint, string Key)[] TracingKeys =
    [
        ("traceparent", PdndMetadataKeys.TraceParent),
        ("tracestate", PdndMetadataKeys.TraceState),
        ("baggage", PdndMetadataKeys.TraceBaggage),
        ("x-correlation-id", PdndMetadataKeys.CorrelationId),
        ("x-request-id", PdndMetadataKeys.RequestId)
    ];

    /// <inheritdoc />
    public PdndCallerMetadata Extract(PdndRequestContext context, PdndMetadataOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        var md = new PdndCallerMetadata();
        var headers = BuildHeaderLookup(context.Headers);

        AddRequestLine(md, context, options);
        AddConnection(md, context);
        AddSecurityHints(md, context.SecurityHints, options);

        if (options.PromoteTracingHeaders)
            AddTracing(md, context.TracingHints, options);

        AddPdnd(md, headers, options);
        AddRawHeaders(md, context.Headers, options);

        if (options.NormalizeForwardedHeaders)
            AddForwardedChain(md, headers, options);

        AddClaims(md, context.Claims, options);

        return md;
    }

    private static void AddRequestLine(PdndCallerMetadata md, PdndRequestContext context, PdndMetadataOptions options)
    {
        if (!string.IsNullOrWhiteSpace(context.Method))
            md.Add(PdndMetadataKeys.HttpMethod, context.Method, PdndMetadataSource.Derived);

        if (!string.IsNullOrWhiteSpace(context.Scheme))
            md.Add(PdndMetadataKeys.HttpScheme, context.Scheme, PdndMetadataSource.Connection);

        AddBounded(md, PdndMetadataKeys.HttpHost, context.Host, PdndMetadataSource.Connection, options);

        if (options.CapturePath)
            AddBounded(md, PdndMetadataKeys.HttpPath, context.Path, PdndMetadataSource.Derived, options);

        if (options.CaptureQueryString)
            AddBounded(md, PdndMetadataKeys.HttpQuery, context.QueryString, PdndMetadataSource.Derived, options);
    }

    private static void AddConnection(PdndCallerMetadata md, PdndRequestContext context)
    {
        if (context.RemoteIpAddress is not null)
            md.Add(PdndMetadataKeys.NetRemoteIp, context.RemoteIpAddress.ToString(), PdndMetadataSource.Connection);

        if (context.RemotePort is not null)
            md.Add(PdndMetadataKeys.NetRemotePort, context.RemotePort.Value.ToString(), PdndMetadataSource.Connection);

        if (context.LocalIpAddress is not null)
            md.Add(PdndMetadataKeys.NetLocalIp, context.LocalIpAddress.ToString(), PdndMetadataSource.Connection);

        if (context.LocalPort is not null)
            md.Add(PdndMetadataKeys.NetLocalPort, context.LocalPort.Value.ToString(), PdndMetadataSource.Connection);
    }

    private static void AddSecurityHints(
        PdndCallerMetadata md, IReadOnlyDictionary<string, string> hints, PdndMetadataOptions options)
    {
        foreach (var (name, value) in hints)
        {
            if (!string.IsNullOrWhiteSpace(name))
                AddBounded(md, SecurityPrefix + name, value, PdndMetadataSource.Tls, options);
        }
    }

    private static void AddTracing(
        PdndCallerMetadata md, IReadOnlyDictionary<string, string> hints, PdndMetadataOptions options)
    {
        foreach (var (hint, key) in TracingKeys)
        {
            if (hints.TryGetValue(hint, out var value))
                AddBounded(md, key, value, PdndMetadataSource.Tracing, options);
        }
    }

    private static void AddClaims(PdndCallerMetadata md, IReadOnlyList<Claim> claims, PdndMetadataOptions options)
    {
        foreach (var claim in claims)
        {
            if (!string.IsNullOrWhiteSpace(claim.Type))
                AddBounded(md, ClaimPrefix + claim.Type, claim.Value, PdndMetadataSource.Claims, options);
        }
    }

    private static void AddForwardedChain(
        PdndCallerMetadata md, IReadOnlyDictionary<string, IReadOnlyList<string>> headers, PdndMetadataOptions options)
    {
        var chain = ForwardedChainParser.Parse(
            GetAllValues(headers, "Forwarded"), GetAllValues(headers, "X-Forwarded-For"));

        AddBounded(md, PdndMetadataKeys.NetForwardedFor, string.Join(", ", chain), PdndMetadataSource.Derived, options);
    }

    private static void AddPdnd(
        PdndCallerMetadata md, IReadOnlyDictionary<string, IReadOnlyList<string>> headers, PdndMetadataOptions options)
    {
        // Shared by every token of the request, created on first use.
        PdndCallerMetadata? scratch = null;

        if (options.ParsePdndVoucherFromAuthorizationBearer &&
            PdndAuthorization.TryGetVoucherToken(GetFirstValue(headers, PdndHeaderNames.Authorization), out var voucher))
        {
            AddToken(md, voucher, PdndVoucherClaimsExtractor.Extract, options, ref scratch);
        }

        if (options.ParsePdndTrackingEvidence)
            AddToken(md, GetTrackingEvidence(headers), PdndTrackingEvidenceExtractor.Extract, options, ref scratch);

        if (options.ParseDpopHeader)
            AddToken(md, GetFirstValue(headers, PdndHeaderNames.DPoP), PdndDpopExtractor.Extract, options, ref scratch);

        if (options.ParseDigestHeader &&
            DigestParser.TryParseDigestHeader(GetFirstValue(headers, PdndHeaderNames.Digest), out var algorithm, out var value))
        {
            AddBounded(md, PdndMetadataKeys.PdndDigestAlg, algorithm, PdndMetadataSource.Header, options);
            AddBounded(md, PdndMetadataKeys.PdndDigestValue, value, PdndMetadataSource.Header, options);
        }

        if (options.ParseContentDigestHeader &&
            DigestParser.TryParseContentDigestHeader(GetFirstValue(headers, PdndHeaderNames.ContentDigest), out algorithm, out value))
        {
            AddBounded(md, PdndMetadataKeys.PdndContentDigestAlg, algorithm, PdndMetadataSource.Header, options);
            AddBounded(md, PdndMetadataKeys.PdndContentDigestValue, value, PdndMetadataSource.Header, options);
        }

        if (options.ParseAgidJwtSignature)
            AddToken(md, GetFirstValue(headers, PdndHeaderNames.AgidJwtSignature), PdndSignatureExtractor.Extract, options, ref scratch);
    }

    /// <summary>
    /// Decodes a token and adds the claims its extractor finds. An absent, oversized, or
    /// malformed token adds nothing.
    /// </summary>
    /// <remarks>
    /// The token extractors are public and take no options, so each one fills a scratch snapshot
    /// and the configured limits are applied while copying it.
    /// </remarks>
    private static void AddToken(
        PdndCallerMetadata md,
        string? token,
        Action<PdndCallerMetadata, JwtParts> extract,
        PdndMetadataOptions options,
        ref PdndCallerMetadata? scratch)
    {
        if (string.IsNullOrWhiteSpace(token) ||
            token.Length > options.MaxTokenLength ||
            !JwtDecoder.TryDecode(token, out var parts))
        {
            return;
        }

        scratch ??= new PdndCallerMetadata();
        scratch.Clear();

        extract(scratch, parts);
        scratch.CopyTo(md, item => ApplyLimits(item, options));
    }

    /// <summary>
    /// Returns the item to store: the same instance when it is within the limits, a truncated
    /// copy when its value is too long, or <c>null</c> when it must not be stored.
    /// </summary>
    private static PdndMetadataItem? ApplyLimits(PdndMetadataItem item, PdndMetadataOptions options)
    {
        if (IsDeniedSignedHeader(item.Key, options))
            return null;

        if (item.Key == PdndMetadataKeys.PdndDpopHtu)
        {
            if (!options.CapturePath)
                return null;

            if (!options.CaptureQueryString)
                item = WithoutQuery(item);
        }

        return item.Value.Length <= options.MaxValueLength
            ? item
            : item with { Value = Truncate(item.Value, options.MaxValueLength) };
    }

    private static PdndMetadataItem WithoutQuery(PdndMetadataItem url)
    {
        var query = url.Value.IndexOf('?');
        return query < 0 ? url : url with { Value = url.Value.Substring(0, query) };
    }

    /// <summary>
    /// A signed header value under a name the deny list covers is withheld, exactly as the raw
    /// header itself would be: signing a credential header must not be a way to store it.
    /// </summary>
    private static bool IsDeniedSignedHeader(string key, PdndMetadataOptions options)
        => key.StartsWith(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix, StringComparison.OrdinalIgnoreCase)
           && options.HeaderDenyList.Contains(key.Substring(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix.Length));

    /// <summary>
    /// The AgID/PDND header name first, the hyphenated spelling only when that is absent or
    /// blank, so that an empty hyphenated header cannot hide a valid official one.
    /// </summary>
    private static string? GetTrackingEvidence(IReadOnlyDictionary<string, IReadOnlyList<string>> headers)
    {
        var official = GetFirstValue(headers, PdndHeaderNames.AgidJwtTrackingEvidenceAlt);

        return string.IsNullOrWhiteSpace(official)
            ? GetFirstValue(headers, PdndHeaderNames.AgidJwtTrackingEvidence)
            : official;
    }

    private static void AddRawHeaders(
        PdndCallerMetadata md, IReadOnlyList<PdndRequestHeader> headers, PdndMetadataOptions options)
    {
        var captured = 0;

        foreach (var header in headers)
        {
            if (!ShouldCapture(header.Name, options))
                continue;

            // Checked after the filters, so that only a header that would have been captured
            // counts as truncated.
            if (captured == options.MaxHeaderCount)
            {
                md.Add(PdndMetadataKeys.MetadataTruncated, "headers", PdndMetadataSource.Derived);
                break;
            }

            captured++;

            var key = PdndMetadataKeys.HeaderPrefix + header.Name.ToLowerInvariant();
            var count = Math.Min(header.Values?.Count ?? 0, options.MaxHeaderValuesPerName);

            for (var i = 0; i < count; i++)
                AddBounded(md, key, header.Values![i], PdndMetadataSource.Header, options);
        }
    }

    private static bool ShouldCapture(string name, PdndMetadataOptions options)
    {
        if (string.IsNullOrWhiteSpace(name) || options.HeaderDenyList.Contains(name))
            return false;

        return IsRawCaptureEnabled(name, options)
            && (options.CaptureAllHeaders || options.HeaderAllowList.Contains(name));
    }

    /// <summary>
    /// The PDND headers have their own switches, which apply even when every header is captured.
    /// Any other header has none, so it is never held back here.
    /// </summary>
    private static bool IsRawCaptureEnabled(string name, PdndMetadataOptions options)
    {
        if (PdndHeaderNames.IsTrackingEvidenceHeader(name))
            return options.CaptureRawTrackingEvidenceHeader;

        if (PdndHeaderNames.IsDpopHeader(name))
            return options.CaptureRawDpopHeader;

        if (PdndHeaderNames.IsDigestHeader(name))
            return options.CaptureRawDigestHeader;

        return !PdndHeaderNames.IsSignatureHeader(name) || options.CaptureRawSignatureHeader;
    }

    /// <summary>
    /// Groups every header value by case-insensitive name, preserving arrival order. Built once
    /// per request, because the PDND headers are looked up one by one.
    /// </summary>
    private static Dictionary<string, IReadOnlyList<string>> BuildHeaderLookup(IReadOnlyList<PdndRequestHeader> headers)
    {
        var lookup = new Dictionary<string, IReadOnlyList<string>>(headers.Count, StringComparer.OrdinalIgnoreCase);

        foreach (var header in headers)
        {
            if (string.IsNullOrWhiteSpace(header.Name) || header.Values is null)
                continue;

            // The common case, one entry per name, stores the caller's list as is: no copy.
            // A repeated name is merged into a new list, never into the caller's.
            lookup[header.Name] = lookup.TryGetValue(header.Name, out var existing)
                ? [.. existing, .. header.Values]
                : header.Values;
        }

        return lookup;
    }

    /// <summary>First value of a header. Token headers use the first value only.</summary>
    private static string? GetFirstValue(IReadOnlyDictionary<string, IReadOnlyList<string>> headers, string name)
        => headers.TryGetValue(name, out var values) && values.Count > 0 ? values[0] : null;

    /// <summary>Every value of a header, across repeated lines, in arrival order.</summary>
    private static IReadOnlyList<string> GetAllValues(IReadOnlyDictionary<string, IReadOnlyList<string>> headers, string name)
        => headers.TryGetValue(name, out var values) ? values : [];

    /// <summary>Adds a value truncated to the configured length; a blank one is ignored.</summary>
    private static void AddBounded(
        PdndCallerMetadata md, string key, string? value, PdndMetadataSource source, PdndMetadataOptions options)
    {
        if (!string.IsNullOrWhiteSpace(value))
            md.Add(key, Truncate(value, options.MaxValueLength), source);
    }

    /// <summary>
    /// Truncates to at most <paramref name="maxLength"/> UTF-16 code units without splitting a
    /// surrogate pair: a lone high surrogate is invalid UTF-16 and can make a downstream encoder
    /// or log sink substitute or reject the whole value.
    /// </summary>
    private static string Truncate(string value, int maxLength)
    {
        if (value.Length <= maxLength)
            return value;

        var cut = char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
        return value.Substring(0, cut);
    }
}
