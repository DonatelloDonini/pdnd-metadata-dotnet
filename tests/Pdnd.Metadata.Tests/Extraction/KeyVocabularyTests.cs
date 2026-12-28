// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Net;
using System.Reflection;
using System.Security.Claims;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Pdnd.Metadata.AspNetCore.Mapping;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Extraction;

/// <summary>
/// The key names are a public contract: dashboards and SIEM rules depend on them. These tests
/// spell them out as text, so that renaming or swapping a constant cannot go unnoticed.
/// </summary>
public sealed class KeyVocabularyTests
{
    [Fact]
    public void ACompleteRequest_ProducesExactlyTheseKeysValuesAndSources()
    {
        const string jose = "{\"alg\":\"RS256\",\"kid\":\"key-1\",\"typ\":\"at+jwt\"}";

        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Scheme = "https";
        http.Request.Protocol = "HTTP/2";
        http.Request.Host = new HostString("erogatore.example.it");
        http.Request.Path = "/v1/resource";
        http.Request.QueryString = new QueryString("?id=42");
        http.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");
        http.Connection.RemotePort = 50000;
        http.Connection.LocalIpAddress = IPAddress.Parse("192.0.2.2");
        http.Connection.LocalPort = 443;
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", "operator")], "test"));

        var headers = http.Request.Headers;
        headers["traceparent"] = "trace-parent";
        headers["tracestate"] = "trace-state";
        headers["baggage"] = "trace-baggage";
        headers["X-Correlation-Id"] = "correlation-1";
        headers["X-Request-Id"] = "request-1";
        headers["X-Forwarded-For"] = "198.51.100.7";
        headers["Digest"] = "SHA-256=legacy=";
        headers["Content-Digest"] = "sha-512=:modern=:";
        headers["Authorization"] = "Bearer " + Base64UrlTestHelper.Jwt(jose,
            """
            {"iss":"v-iss","sub":"v-sub","aud":["v-aud-1","v-aud-2"],"jti":"v-jti","iat":1,"nbf":2,"exp":3,
             "purposeId":"v-purpose","clientId":"v-client","client_id":"v-client-id","organizationId":"v-org",
             "dnonce":"v-dnonce","consumerId":"v-consumer","producerId":"v-producer","eserviceId":"v-eservice",
             "descriptorId":"v-descriptor","interactionId":"v-interaction","scope":"v-scope","urlCallback":"v-callback",
             "cnf":{"jkt":"v-jkt"},"digest":{"alg":"v-digest-alg","value":"v-digest-value"}}
            """, "sig");
        headers["Agid-JWT-TrackingEvidence"] = Base64UrlTestHelper.Jwt(jose,
            """
            {"iss":"t-iss","sub":"t-sub","aud":"t-aud","jti":"t-jti","iat":11,"nbf":12,"exp":13,"userID":"t-user",
             "userLocation":"t-location","LoA":"t-loa","purposeId":"t-purpose","dnonce":"t-dnonce"}
            """, "sig");
        headers["DPoP"] = Base64UrlTestHelper.Jwt(jose,
            """{"htm":"POST","htu":"d-htu","jti":"d-jti","iat":21,"exp":23,"ath":"d-ath","nonce":"d-nonce"}""", "sig");
        headers["Agid-JWT-Signature"] = Base64UrlTestHelper.Jwt(jose,
            """
            {"iss":"s-iss","sub":"s-sub","aud":"s-aud","jti":"s-jti","iat":31,"exp":33,
             "signed_headers":[{"digest":"s-digest"},{"content-type":"s-type"}]}
            """, "sig");

        var metadata = new DefaultPdndMetadataExtractor().Extract(
            HttpContextPdndRequestContextMapper.Map(http), new PdndMetadataOptions());

        var actual = metadata.Snapshot().SelectMany(entry => entry.Value)
            .Select(item => $"{item.Key} = {item.Value} ({item.Source})");

        actual.Should().BeEquivalentTo(
            """
            http.method = POST (Derived)
            http.scheme = https (Connection)
            http.host = erogatore.example.it (Connection)
            http.path = /v1/resource (Derived)
            http.query = ?id=42 (Derived)
            net.remote_ip = 192.0.2.1 (Connection)
            net.remote_port = 50000 (Connection)
            net.local_ip = 192.0.2.2 (Connection)
            net.local_port = 443 (Connection)
            net.forwarded_for = 198.51.100.7 (Derived)
            security.https = true (Tls)
            security.http.protocol = HTTP/2 (Tls)
            claim.role = operator (Claims)
            trace.traceparent = trace-parent (Tracing)
            trace.tracestate = trace-state (Tracing)
            trace.baggage = trace-baggage (Tracing)
            correlation.id = correlation-1 (Tracing)
            request.id = request-1 (Tracing)
            pdnd.voucher.alg = RS256 (Header)
            pdnd.voucher.kid = key-1 (Header)
            pdnd.voucher.typ = at+jwt (Header)
            pdnd.voucher.iss = v-iss (Claims)
            pdnd.voucher.sub = v-sub (Claims)
            pdnd.voucher.aud = v-aud-1, v-aud-2 (Claims)
            pdnd.voucher.jti = v-jti (Claims)
            pdnd.voucher.iat = 1 (Claims)
            pdnd.voucher.nbf = 2 (Claims)
            pdnd.voucher.exp = 3 (Claims)
            pdnd.voucher.purposeId = v-purpose (Claims)
            pdnd.voucher.clientId = v-client (Claims)
            pdnd.voucher.client_id = v-client-id (Claims)
            pdnd.voucher.organizationId = v-org (Claims)
            pdnd.voucher.dnonce = v-dnonce (Claims)
            pdnd.voucher.consumerId = v-consumer (Claims)
            pdnd.voucher.producerId = v-producer (Claims)
            pdnd.voucher.eserviceId = v-eservice (Claims)
            pdnd.voucher.descriptorId = v-descriptor (Claims)
            pdnd.voucher.interactionId = v-interaction (Claims)
            pdnd.voucher.scope = v-scope (Claims)
            pdnd.voucher.urlCallback = v-callback (Claims)
            pdnd.voucher.cnf.jkt = v-jkt (Claims)
            pdnd.voucher.digest.alg = v-digest-alg (Claims)
            pdnd.voucher.digest.value = v-digest-value (Claims)
            pdnd.trackingEvidence.alg = RS256 (Header)
            pdnd.trackingEvidence.kid = key-1 (Header)
            pdnd.trackingEvidence.typ = at+jwt (Header)
            pdnd.trackingEvidence.iss = t-iss (Claims)
            pdnd.trackingEvidence.sub = t-sub (Claims)
            pdnd.trackingEvidence.aud = t-aud (Claims)
            pdnd.trackingEvidence.jti = t-jti (Claims)
            pdnd.trackingEvidence.iat = 11 (Claims)
            pdnd.trackingEvidence.nbf = 12 (Claims)
            pdnd.trackingEvidence.exp = 13 (Claims)
            pdnd.trackingEvidence.userID = t-user (Claims)
            pdnd.trackingEvidence.userLocation = t-location (Claims)
            pdnd.trackingEvidence.LoA = t-loa (Claims)
            pdnd.trackingEvidence.purposeId = t-purpose (Claims)
            pdnd.trackingEvidence.dnonce = t-dnonce (Claims)
            pdnd.dpop.alg = RS256 (Header)
            pdnd.dpop.kid = key-1 (Header)
            pdnd.dpop.typ = at+jwt (Header)
            pdnd.dpop.htm = POST (Claims)
            pdnd.dpop.htu = d-htu (Claims)
            pdnd.dpop.jti = d-jti (Claims)
            pdnd.dpop.iat = 21 (Claims)
            pdnd.dpop.exp = 23 (Claims)
            pdnd.dpop.ath = d-ath (Claims)
            pdnd.dpop.nonce = d-nonce (Claims)
            pdnd.digest.alg = SHA-256 (Header)
            pdnd.digest.value = legacy= (Header)
            pdnd.content_digest.alg = sha-512 (Header)
            pdnd.content_digest.value = modern= (Header)
            pdnd.signature.alg = RS256 (Header)
            pdnd.signature.kid = key-1 (Header)
            pdnd.signature.typ = at+jwt (Header)
            pdnd.signature.iss = s-iss (Claims)
            pdnd.signature.sub = s-sub (Claims)
            pdnd.signature.aud = s-aud (Claims)
            pdnd.signature.jti = s-jti (Claims)
            pdnd.signature.iat = 31 (Claims)
            pdnd.signature.exp = 33 (Claims)
            pdnd.signature.signed_headers = digest, content-type (Claims)
            pdnd.signature.signed_header.digest = s-digest (Claims)
            pdnd.signature.signed_header.content-type = s-type (Claims)
            http.header.traceparent = trace-parent (Header)
            http.header.tracestate = trace-state (Header)
            http.header.baggage = trace-baggage (Header)
            http.header.x-correlation-id = correlation-1 (Header)
            http.header.x-request-id = request-1 (Header)
            http.header.x-forwarded-for = 198.51.100.7 (Header)
            http.header.digest = SHA-256=legacy= (Header)
            http.header.content-digest = sha-512=:modern=: (Header)
            """.ReplaceLineEndings("\n").Split('\n'));
    }

    [Fact]
    public void EveryKeyConstant_IsUnique_AndDocumentedInTheSpecification()
    {
        var schema = RepositoryFiles.ReadAllText("spec", "PDND_METADATA_SCHEMA.md");
        var keys = typeof(PdndMetadataKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        keys.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
        keys.Where(key => !schema.Contains('`' + key)).Should().BeEmpty("every key is part of the specification");
    }
}
