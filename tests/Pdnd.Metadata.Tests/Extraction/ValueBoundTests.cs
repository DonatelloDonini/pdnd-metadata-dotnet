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
/// <see cref="PdndMetadataOptions.MaxValueLength"/> applies to every value a caller controls.
/// </summary>
public sealed class ValueBoundTests
{
    private static PdndRequestContext Context(params PdndRequestHeader[] headers) => new()
    {
        Method = "GET",
        Path = "/x",
        Headers = headers
    };

    [Fact]
    public void Extract_TruncatesTokenClaims_ToMaxValueLength()
    {
        var longValue = new string('p', 500);
        var voucher = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}",
            "{\"purposeId\":\"" + longValue + "\"}",
            "sig");
        var signature = Base64UrlTestHelper.Jwt(
            "{\"alg\":\"RS256\"}",
            "{\"signed_headers\":[{\"digest\":\"SHA-256=" + longValue + "\"}]}",
            "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(
                new PdndRequestHeader("Authorization", new[] { "Bearer " + voucher }),
                new PdndRequestHeader("Agid-JWT-Signature", new[] { signature }),
                new PdndRequestHeader("Digest", new[] { "SHA-256=" + longValue })),
            new PdndMetadataOptions { MaxValueLength = 32 });

        md.GetFirstValue(PdndMetadataKeys.PdndVoucherPurposeId).Should().HaveLength(32);
        md.GetFirstValue(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + "digest").Should().HaveLength(32);
        md.GetFirstValue(PdndMetadataKeys.PdndDigestValue).Should().HaveLength(32);
        md.GetFirstValue(PdndMetadataKeys.PdndVoucherAlg).Should().Be("RS256");
    }

    [Fact]
    public void PathAndHost_AreBoundedByMaxValueLength()
    {
        var context = new PdndRequestContext { Method = "GET", Path = "/" + new string('p', 100), Host = new string('h', 100) };

        var md = new DefaultPdndMetadataExtractor().Extract(context, new PdndMetadataOptions { MaxValueLength = 10 });

        md.GetFirstValue(PdndMetadataKeys.HttpPath).Should().HaveLength(10);
        md.GetFirstValue(PdndMetadataKeys.HttpHost).Should().HaveLength(10);
    }

    [Fact]
    public void Truncation_NeverSplitsASurrogatePair()
    {
        // "aaa" followed by an emoji (a surrogate pair): a bound of 4 falls between its halves.
        var context = new PdndRequestContext { Method = "GET", Path = "aaa\U0001F600b" };

        var path = new DefaultPdndMetadataExtractor().Extract(context, new PdndMetadataOptions { MaxValueLength = 4 })
            .GetFirstValue(PdndMetadataKeys.HttpPath);

        path.Should().Be("aaa");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    public void ATokenIsRead_UpToAndIncludingMaxTokenLength(int margin, bool expected)
    {
        var token = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"htm\":\"POST\"}", "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("DPoP", new[] { token })),
            new PdndMetadataOptions { MaxTokenLength = token.Length + margin });

        (md.GetFirstValue(PdndMetadataKeys.PdndDpopHtm) is not null).Should().Be(expected);
    }

    [Fact]
    public void EachToken_ContributesItsClaimsOnce()
    {
        var token = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"jti\":\"id-1\"}", "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(
                new PdndRequestHeader("Authorization", new[] { "Bearer " + token }),
                new PdndRequestHeader("Agid-JWT-TrackingEvidence", new[] { token }),
                new PdndRequestHeader("DPoP", new[] { token }),
                new PdndRequestHeader("Agid-JWT-Signature", new[] { token })),
            new PdndMetadataOptions());

        md.Snapshot().Where(entry => entry.Key.StartsWith("pdnd.")).Should().HaveCount(8)
            .And.OnlyContain(entry => entry.Value.Count == 1);
    }
}
