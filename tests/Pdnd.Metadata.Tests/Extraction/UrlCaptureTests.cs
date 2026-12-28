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
/// The path and the query string may identify a person, so each can be left out of the snapshot,
/// including the copy of the URL inside the DPoP proof.
/// </summary>
public sealed class UrlCaptureTests
{
    private const string PersonInPath = "PATH12345";
    private const string PersonInQuery = "QUERY6789";
    private const string Url = "https://erogatore.example.it/persone/" + PersonInPath;

    private static PdndCallerMetadata Extract(PdndMetadataOptions options, string htu = Url)
    {
        var proof = Base64UrlTestHelper.Jwt(
            "{\"typ\":\"dpop+jwt\"}", "{\"htm\":\"GET\",\"htu\":\"" + htu + "\"}", "sig");

        return new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Path = "/persone/" + PersonInPath,
            QueryString = "?idAnpr=" + PersonInQuery,
            Headers = new[] { new PdndRequestHeader("DPoP", new[] { proof }) }
        }, options);
    }

    private static IEnumerable<string> Values(PdndCallerMetadata metadata)
        => metadata.Snapshot().Values.SelectMany(items => items).Select(item => item.Value);

    [Fact]
    public void ByDefault_TheWholeUrlIsStored()
    {
        var metadata = Extract(new PdndMetadataOptions());

        metadata.GetFirstValue(PdndMetadataKeys.HttpPath).Should().Be("/persone/" + PersonInPath);
        metadata.GetFirstValue(PdndMetadataKeys.HttpQuery).Should().Be("?idAnpr=" + PersonInQuery);
        metadata.GetFirstValue(PdndMetadataKeys.PdndDpopHtu).Should().Be(Url);
    }

    [Fact]
    public void WithoutCapturePath_NoValueContainsThePath()
    {
        var metadata = Extract(new PdndMetadataOptions { CapturePath = false });

        Values(metadata).Should().NotContain(value => value.Contains(PersonInPath));
        metadata.GetFirstValue(PdndMetadataKeys.HttpQuery).Should().NotBeNull();
        metadata.GetFirstValue(PdndMetadataKeys.PdndDpopHtm).Should().Be("GET", "the rest of the proof is kept");
    }

    [Fact]
    public void WithoutCaptureQueryString_NoValueContainsTheQuery()
    {
        // RFC 9449 excludes the query from htu, but the proof is written by the caller.
        var metadata = Extract(
            new PdndMetadataOptions { CaptureQueryString = false },
            htu: Url + "?idAnpr=" + PersonInQuery);

        Values(metadata).Should().NotContain(value => value.Contains(PersonInQuery));
        metadata.GetFirstValue(PdndMetadataKeys.HttpPath).Should().NotBeNull();
        metadata.GetFirstValue(PdndMetadataKeys.PdndDpopHtu).Should().Be(Url);
    }

    [Fact]
    public void AnHtuMadeOnlyOfAQuery_IsDroppedWithTheQuery()
    {
        var metadata = Extract(new PdndMetadataOptions { CaptureQueryString = false }, htu: "?" + PersonInQuery);

        metadata.GetValues(PdndMetadataKeys.PdndDpopHtu).Should().BeEmpty();
    }

    [Fact]
    public void WithoutCapturePath_PathExclusionsStillApply()
    {
        var options = new PdndMetadataOptions { CapturePath = false };
        options.PathExclusions.Add("/health");

        options.IsPathExcluded("/health/ready").Should().BeTrue();
    }
}
