// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Diagnostics;
using Pdnd.Metadata.AspNetCore.Binding;
using Pdnd.Metadata.AspNetCore.Extensions;
using Pdnd.Metadata.Diagnostics;
using Pdnd.Metadata.Extraction;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddPdndMetadata(options =>
{
    // Generic behavior
    // Recommended posture: capture only what is explicitly governed.
    // Set this to true in local development if you need to inspect every inbound header.
    options.CaptureAllHeaders = false;

    options.PathExclusions.Add("/health");
    options.PathExclusions.Add("/metrics");

    // Keep secrets out (Authorization/Cookies are already denied by default)
    options.HeaderDenyList.Add("X-Api-Key"); // example

    // PDND parsing (best-effort, no validation)
    options.ParsePdndVoucherFromAuthorizationBearer = true;
    options.ParsePdndTrackingEvidence = true;
    options.ParseDpopHeader = true;
    options.ParseDigestHeader = true;
    options.ParseContentDigestHeader = true;
    options.ParseAgidJwtSignature = true;

    // Recommended defaults: do not store signed blobs as raw headers
    options.CaptureRawTrackingEvidenceHeader = false;
    options.CaptureRawDpopHeader = false;
    options.CaptureRawSignatureHeader = false;

    // Digest is less sensitive; keep raw if you want (or set false)
    options.CaptureRawDigestHeader = true;

    // Guard-rail
    options.MaxTokenLength = 16_384;
});

// Optional: only needed to change the defaults. The counter dimensions come from a voucher that
// is not verified here, so the number of distinct values recorded for each one is bounded.
builder.Services.AddPdndDiagnostics(options => options.MaxDistinctValuesPerDimension = 200);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// In a real service, place this after UseAuthentication() and before UseAuthorization().
app.UsePdndMetadata();

// Reads the snapshot produced above: it writes tags on the request activity and increments the
// "pdnd.requests" counter. OpenTelemetry picks both up with AddAspNetCoreInstrumentation() and
// AddMeter(PdndInstrumentation.MeterName).
app.UsePdndDiagnostics();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => { c.RoutePrefix = "swagger"; });
}

app.MapControllers();

app.MapGet("/minimal/metadata", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    return Results.Ok(new
    {
        createdAtUtc = md.CreatedAtUtc,
        correlationId = md.GetFirstValue(PdndMetadataKeys.CorrelationId),
        remoteIp = md.GetFirstValue(PdndMetadataKeys.NetRemoteIp),
        forwardedFor = md.GetFirstValue(PdndMetadataKeys.NetForwardedFor),
        traceparent = md.GetFirstValue(PdndMetadataKeys.TraceParent),
        items = md.Snapshot()
    });
})
.WithName("GetPdndMetadata");

app.MapGet("/minimal/headers", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    var headers = md.Snapshot()
        .Where(kvp => kvp.Key.StartsWith(PdndMetadataKeys.HeaderPrefix, StringComparison.OrdinalIgnoreCase))
        .ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.Select(x => new { x.Value, x.Source }).ToArray(),
            StringComparer.OrdinalIgnoreCase);

    return Results.Ok(headers);
})
.WithName("GetCapturedHeaders");

app.MapGet("/minimal/pdnd", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    return Results.Ok(new
    {
        voucher = new
        {
            iss = md.GetFirstValue(PdndMetadataKeys.PdndVoucherIss),
            sub = md.GetFirstValue(PdndMetadataKeys.PdndVoucherSub),
            aud = md.GetFirstValue(PdndMetadataKeys.PdndVoucherAud),
            jti = md.GetFirstValue(PdndMetadataKeys.PdndVoucherJti),
            iat = md.GetFirstValue(PdndMetadataKeys.PdndVoucherIat),
            nbf = md.GetFirstValue(PdndMetadataKeys.PdndVoucherNbf),
            exp = md.GetFirstValue(PdndMetadataKeys.PdndVoucherExp),
            purposeId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId),
            clientId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherClientIdUnderscore)
                       ?? md.GetFirstValue(PdndMetadataKeys.PdndVoucherClientId),
            consumerId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId),
            producerId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherProducerId),
            eserviceId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherEserviceId),
            descriptorId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherDescriptorId),
            interactionId = md.GetFirstValue(PdndMetadataKeys.PdndVoucherInteractionId),
            scope = md.GetFirstValue(PdndMetadataKeys.PdndVoucherScope),
            urlCallback = md.GetFirstValue(PdndMetadataKeys.PdndVoucherUrlCallback),
            cnfJkt = md.GetFirstValue(PdndMetadataKeys.PdndVoucherCnfJkt)
        },
        trackingEvidence = new
        {
            alg = md.GetFirstValue(PdndMetadataKeys.PdndTrackingAlg),
            kid = md.GetFirstValue(PdndMetadataKeys.PdndTrackingKid),
            typ = md.GetFirstValue(PdndMetadataKeys.PdndTrackingTyp),
            iss = md.GetFirstValue(PdndMetadataKeys.PdndTrackingIss),
            sub = md.GetFirstValue(PdndMetadataKeys.PdndTrackingSub),
            jti = md.GetFirstValue(PdndMetadataKeys.PdndTrackingJti),
            userID = md.GetFirstValue(PdndMetadataKeys.PdndTrackingUserId),
            userLocation = md.GetFirstValue(PdndMetadataKeys.PdndTrackingUserLocation),
            LoA = md.GetFirstValue(PdndMetadataKeys.PdndTrackingLoA)
        },
        dpop = new
        {
            alg = md.GetFirstValue(PdndMetadataKeys.PdndDpopAlg),
            kid = md.GetFirstValue(PdndMetadataKeys.PdndDpopKid),
            typ = md.GetFirstValue(PdndMetadataKeys.PdndDpopTyp),
            htm = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtm),
            htu = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtu),
            jti = md.GetFirstValue(PdndMetadataKeys.PdndDpopJti),
            iat = md.GetFirstValue(PdndMetadataKeys.PdndDpopIat)
        },
        digest = new
        {
            alg = md.GetFirstValue(PdndMetadataKeys.PdndDigestAlg),
            value = md.GetFirstValue(PdndMetadataKeys.PdndDigestValue)
        },
        contentDigest = new
        {
            alg = md.GetFirstValue(PdndMetadataKeys.PdndContentDigestAlg),
            value = md.GetFirstValue(PdndMetadataKeys.PdndContentDigestValue)
        },
        signature = new
        {
            alg = md.GetFirstValue(PdndMetadataKeys.PdndSignatureAlg),
            kid = md.GetFirstValue(PdndMetadataKeys.PdndSignatureKid),
            typ = md.GetFirstValue(PdndMetadataKeys.PdndSignatureTyp),
            iss = md.GetFirstValue(PdndMetadataKeys.PdndSignatureIss),
            sub = md.GetFirstValue(PdndMetadataKeys.PdndSignatureSub),
            jti = md.GetFirstValue(PdndMetadataKeys.PdndSignatureJti),
            iat = md.GetFirstValue(PdndMetadataKeys.PdndSignatureIat),
            exp = md.GetFirstValue(PdndMetadataKeys.PdndSignatureExp),
            signed_headers = md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders)
        }
    });
})
.WithName("GetPdndFields");

app.MapGet("/minimal/dpop", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    return Results.Ok(new
    {
        alg = md.GetFirstValue(PdndMetadataKeys.PdndDpopAlg),
        kid = md.GetFirstValue(PdndMetadataKeys.PdndDpopKid),
        typ = md.GetFirstValue(PdndMetadataKeys.PdndDpopTyp),
        htm = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtm),
        htu = md.GetFirstValue(PdndMetadataKeys.PdndDpopHtu),
        jti = md.GetFirstValue(PdndMetadataKeys.PdndDpopJti),
        iat = md.GetFirstValue(PdndMetadataKeys.PdndDpopIat)
    });
})
.WithName("GetDpopFields");

// Shows what Pdnd.Metadata.Diagnostics wrote on the activity ASP.NET Core created for the request
app.MapGet("/minimal/activity", () =>
    Results.Ok(Activity.Current?.TagObjects
        .Where(tag => tag.Key.StartsWith("pdnd.", StringComparison.Ordinal))
        .ToDictionary(tag => tag.Key, tag => tag.Value)))
.WithName("GetActivityTags");

app.MapGet("/minimal/sanity", (PdndCallerMetadataParameter pdnd) =>
{
    var md = pdnd.Value;

    var hasRawAuthorization = md.Snapshot().Keys.Any(k =>
        k.Equals("http.header.authorization", StringComparison.OrdinalIgnoreCase));

    var hasRawDpop = md.Snapshot().Keys.Any(k =>
        k.Equals("http.header.dpop", StringComparison.OrdinalIgnoreCase));

    var hasRawTrackingEvidence = md.Snapshot().Keys.Any(k =>
        k.Equals("http.header.agid-jwt-tracking-evidence", StringComparison.OrdinalIgnoreCase) ||
        k.Equals("http.header.agid-jwt-trackingevidence", StringComparison.OrdinalIgnoreCase));

    var hasRawSignature = md.Snapshot().Keys.Any(k =>
        k.Equals("http.header.agid-jwt-signature", StringComparison.OrdinalIgnoreCase));

    return Results.Ok(new
    {
        ok = !hasRawAuthorization && !hasRawDpop && !hasRawTrackingEvidence && !hasRawSignature,
        hasRawAuthorizationHeaderCaptured = hasRawAuthorization,
        hasRawDpopHeaderCaptured = hasRawDpop,
        hasRawTrackingEvidenceHeaderCaptured = hasRawTrackingEvidence,
        hasRawSignatureHeaderCaptured = hasRawSignature
    });
})
.WithName("GetSanityChecks");

app.Run();
