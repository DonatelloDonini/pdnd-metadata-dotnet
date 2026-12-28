// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Extraction;

/// <summary>
/// Which header, and which of its values, each PDND token is read from.
/// </summary>
public sealed class TokenHeaderSelectionTests
{
    private static PdndRequestContext Context(params PdndRequestHeader[] headers) => new()
    {
        Method = "GET",
        Path = "/x",
        Headers = headers
    };

    [Fact]
    public void Extract_ReadsTheVoucher_FromADpopBoundAuthorizationHeader()
    {
        var voucher = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\",\"typ\":\"at+jwt\"}",
            "{\"purposeId\":\"purpose-dpop\",\"organizationId\":\"org-dpop\",\"cnf\":{\"jkt\":\"x\"}}",
            "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("Authorization", new[] { "DPoP " + voucher })),
            new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId).Should().Be("purpose-dpop");
        md.GetFirstValue(PdndMetadataKeys.PdndVoucherOrganizationId).Should().Be("org-dpop");
        md.GetFirstValue("http.header.authorization").Should().BeNull();
    }

    [Fact]
    public void Extract_TokenHeaders_UseTheFirstValueOnly()
    {
        var first = Base64UrlTestHelper.Jwt("{\"alg\":\"ES256\"}", "{\"htm\":\"GET\"}", "s");
        var second = Base64UrlTestHelper.Jwt("{\"alg\":\"ES256\"}", "{\"htm\":\"POST\"}", "s");

        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("DPoP", new[] { first, second })),
            new PdndMetadataOptions());

        md.GetValues(PdndMetadataKeys.PdndDpopHtm).Should().Equal("GET");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-token")]
    public void AnUnusableHyphenatedHeader_DoesNotHideTheOfficialTrackingEvidence(string hyphenated)
    {
        var evidence = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"jti\":\"te-1\"}", "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Headers = new[]
            {
                new PdndRequestHeader("Agid-JWT-Tracking-Evidence", new[] { hyphenated }),
                new PdndRequestHeader("Agid-JWT-TrackingEvidence", new[] { evidence })
            }
        }, new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.PdndTrackingJti).Should().Be("te-1");
    }

    [Fact]
    public void ABlankOfficialTrackingEvidence_DoesNotHideTheHyphenatedOne()
    {
        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Headers = new[]
            {
                new PdndRequestHeader("Agid-JWT-TrackingEvidence", new[] { " " }),
                new PdndRequestHeader("Agid-JWT-Tracking-Evidence",
                    new[] { Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"jti\":\"evidence-1\"}", "sig") })
            }
        }, new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.PdndTrackingJti).Should().Be("evidence-1");
    }
}
