// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Pdnd;

/// <summary>
/// Covers the ModI <c>signed_headers</c> claim, which is an array rather than a scalar.
/// A string-only reader would silently leave the canonical key out of every conformant request.
/// </summary>
public sealed class PdndSignedHeadersTests
{
    private static PdndCallerMetadata Extract(string signatureToken, PdndMetadataOptions? options = null)
    {
        var context = new PdndRequestContext
        {
            Method = "GET",
            Scheme = "https",
            Host = "erogatore.example.it",
            Path = "/v1/resource",
            Headers = new List<PdndRequestHeader>
            {
                new("Agid-JWT-Signature", new[] { signatureToken })
            }
        };

        return new DefaultPdndMetadataExtractor().Extract(context, options ?? new PdndMetadataOptions());
    }

    [Fact]
    public void Extract_WithModiArrayOfObjects_PopulatesSignedHeaderNames()
    {
        var token = Base64UrlTestHelper.Jwt(
            """{"alg":"RS256","kid":"k1"}""",
            """{"iss":"fruitore","signed_headers":[{"digest":"SHA-256=abc="},{"content-type":"application/json"}]}""");

        var metadata = Extract(token);

        metadata.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders)
            .Should().Be("digest, content-type");
    }

    [Fact]
    public void Extract_WithModiArrayOfObjects_PopulatesEachSignedHeaderValue()
    {
        var token = Base64UrlTestHelper.Jwt(
            """{"alg":"RS256"}""",
            """{"signed_headers":[{"digest":"SHA-256=abc="},{"content-type":"application/json"}]}""");

        var metadata = Extract(token);

        metadata.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "digest")
            .Should().Be("SHA-256=abc=");
        metadata.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "content-type")
            .Should().Be("application/json");
    }

    [Fact]
    public void Extract_WithArrayOfNames_NormalizesToLowercase()
    {
        var token = Base64UrlTestHelper.Jwt(
            """{"alg":"RS256"}""",
            """{"signed_headers":["Digest","Content-Type"]}""");

        Extract(token).GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders)
            .Should().Be("digest, content-type");
    }

    [Fact]
    public void Extract_WithCommaSeparatedString_IsAccepted()
    {
        var token = Base64UrlTestHelper.Jwt(
            """{"alg":"RS256"}""",
            """{"signed_headers":"Digest, Content-Type"}""");

        Extract(token).GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders)
            .Should().Be("digest, content-type");
    }

    [Fact]
    public void Extract_WithoutClaim_ProducesNoKey()
    {
        var token = Base64UrlTestHelper.Jwt("""{"alg":"RS256"}""", """{"iss":"fruitore"}""");

        Extract(token).GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().BeNull();
    }

    [Fact]
    public void Extract_WithEmptyArray_ProducesNoKey()
    {
        var token = Base64UrlTestHelper.Jwt("""{"alg":"RS256"}""", """{"signed_headers":[]}""");

        Extract(token).GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().BeNull();
    }

    [Fact]
    public void Extract_WithMalformedClaim_DoesNotThrowAndProducesNoKey()
    {
        var token = Base64UrlTestHelper.Jwt("""{"alg":"RS256"}""", """{"signed_headers":42}""");

        Extract(token).GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().BeNull();
    }

    [Theory]
    [InlineData("authorization")]
    [InlineData("Proxy-Authorization")]
    [InlineData("cookie")]
    public void SignedCredentialHeaders_AreNeverStored(string name)
    {
        var voucher = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"purposeId\":\"p\"}", "sig");
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}",
            "{\"signed_headers\":[{\"digest\":\"SHA-256=a=\"},{\"" + name + "\":\"Bearer " + voucher + "\"}]}",
            "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[] { new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }) }
        }, new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "digest").Should().Be("SHA-256=a=");
        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + name.ToLowerInvariant()).Should().BeNull();
        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().Contain(name.ToLowerInvariant(),
            "the name stays listed; only the value is withheld");
        md.Snapshot().Values.SelectMany(items => items).Should().NotContain(i => i.Value.Contains(voucher));
    }

    [Theory]
    [InlineData(" authorization")]
    [InlineData("authorization ")]
    [InlineData("\tAuthorization")]
    [InlineData(" x-api-key")]
    public void SignedCredentialHeaders_CannotBeSmuggledWithPadding(string paddedName)
    {
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}",
            "{\"signed_headers\":[{\"" + paddedName.Replace("\t", "\\t") + "\":\"secret-credential\"}]}",
            "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[] { new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }) }
        }, new PdndMetadataOptions());

        md.Snapshot().Values.SelectMany(items => items).Should().NotContain(i => i.Value == "secret-credential");
        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().Be(paddedName.Trim().ToLowerInvariant());
    }

    [Theory]
    [InlineData("\\u200Bauthorization")]   // zero-width space, not removed by Trim()
    [InlineData("authorization\\u200B")]
    [InlineData("\\uFEFFauthorization")]   // byte order mark
    [InlineData("x-api-key\\u200B")]
    [InlineData("auth orization")]         // inner space: not a header name either
    public void SignedHeaderNames_ThatAreNotHttpTokens_DoNotBecomeKeys(string jsonEscapedName)
    {
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}",
            "{\"signed_headers\":[{\"digest\":\"SHA-256=a=\"},{\"" + jsonEscapedName + "\":\"secret-credential\"}]}",
            "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[] { new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }) }
        }, new PdndMetadataOptions());

        md.Snapshot().Values.SelectMany(items => items).Should().NotContain(i => i.Value == "secret-credential");
        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "digest").Should().Be("SHA-256=a=");
    }

    [Fact]
    public void SignedHeaders_UnderAConfiguredDenyListName_AreNotStored()
    {
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}", "{\"signed_headers\":[{\"x-api-key\":\"secret-key\"}]}", "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[] { new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }) }
        }, new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "x-api-key").Should().BeNull();
    }

    [Fact]
    public void SignedHeaderNames_BeyondTheBound_DoNotBecomeKeys()
    {
        var longName = new string('x', 300);
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}", "{\"signed_headers\":[{\"" + longName + "\":\"v\"}]}", "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[] { new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }) }
        }, new PdndMetadataOptions());

        md.Snapshot().Keys.Should().NotContain(k => k.Length > 300);
    }

    [Theory]
    [InlineData("authorization")]
    [InlineData("proxy-authorization")]
    [InlineData("cookie")]
    [InlineData("set-cookie")]
    public void SignedCredentialHeaders_AreWithheld_EvenWithAnEmptyDenyList(string name)
    {
        var options = new PdndMetadataOptions();
        options.HeaderDenyList.Clear();

        var md = ExtractSigned("[{\"" + name + "\":\"secret-credential\"}]", options);

        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().Be(name);
        md.Snapshot().Values.SelectMany(items => items).Should().NotContain(i => i.Value == "secret-credential");
    }

    [Theory]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void ASignedHeaderName_BecomesAKey_UpTo256Characters(int length, bool expected)
    {
        var name = new string('x', length);

        var md = ExtractSigned("[{\"" + name + "\":\"value\"}]", new PdndMetadataOptions());

        (md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + name) == "value").Should().Be(expected);
    }

    [Fact]
    public void SignedHeaderNames_InAnArrayOfStrings_AreTrimmed()
    {
        ExtractSigned("[\" Digest \",\"Content-Type\"]", new PdndMetadataOptions())
            .GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaders).Should().Be("digest, content-type");
    }

    private static PdndCallerMetadata ExtractSigned(string signedHeaders, PdndMetadataOptions options)
        => new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "POST",
            Headers = new[]
            {
                new PdndRequestHeader("Agid-JWT-Signature", new[]
                {
                    Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"signed_headers\":" + signedHeaders + "}", "sig")
                })
            }
        }, options);
}
