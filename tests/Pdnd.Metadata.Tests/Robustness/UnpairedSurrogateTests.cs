// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Robustness;

/// <summary>
/// An escape such as <c>\ud800</c> is valid JSON (RFC 8259 §8.2) but has no .NET string value.
/// It costs the claim that carries it, never the claims read after it.
/// </summary>
public sealed class UnpairedSurrogateTests
{
    private static PdndCallerMetadata Extract(string headerName, string prefix, string payload)
        => new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Headers = new[]
            {
                new PdndRequestHeader(headerName, new[]
                {
                    prefix + Base64UrlTestHelper.Jwt("""{"alg":"RS256"}""", payload, "sig")
                })
            }
        }, new PdndMetadataOptions());

    [Theory]
    [InlineData(""" "sub":"\ud800" """, PdndMetadataKeys.PdndVoucherSub)]
    [InlineData(""" "aud":"\udc00" """, PdndMetadataKeys.PdndVoucherAud)]
    [InlineData(""" "aud":["\ud800"] """, PdndMetadataKeys.PdndVoucherAud)]
    [InlineData(""" "\ud800":"x" """, PdndMetadataKeys.PdndVoucherSub)]
    public void AnUnreadableClaim_IsTheOnlyOneLost(string claim, string lostKey)
    {
        var md = Extract("Authorization", "Bearer ",
            $$"""{"iss":"interop",{{claim}},"purposeId":"p-1","consumerId":"c-1"}""");

        md.GetFirstValue(lostKey).Should().BeNull();
        md.GetFirstValue(PdndMetadataKeys.PdndVoucherIss).Should().Be("interop");
        md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId).Should().Be("p-1");
        md.GetFirstValue(PdndMetadataKeys.PdndVoucherConsumerId).Should().Be("c-1");
    }

    [Fact]
    public void AnUnreadableAudienceEntry_LeavesTheOtherEntries()
    {
        var md = Extract("Authorization", "Bearer ", """{"aud":["a","\ud800","b"]}""");

        md.GetFirstValue(PdndMetadataKeys.PdndVoucherAud).Should().Be("a, b");
    }

    [Fact]
    public void AnUnreadableSignedHeader_LeavesTheOtherSignedHeaders()
    {
        var md = Extract("Agid-JWT-Signature", string.Empty,
            """{"signed_headers":[{"\ud800":"x"},{"content-type":"\ud800"},"\ud800",{"digest":"SHA-256=abc="}]}""");

        md.GetFirstValue("pdnd.signature.signed_headers").Should().Be("content-type, digest");
        md.GetFirstValue("pdnd.signature.signed_header.content-type").Should().BeNull();
        md.GetFirstValue("pdnd.signature.signed_header.digest").Should().Be("SHA-256=abc=");
    }
}
