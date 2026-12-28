// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;

namespace Pdnd.Metadata.Tests.Extraction;

/// <summary>
/// The client address chain, which proxies may spread over several header lines.
/// </summary>
public sealed class ForwardedChainTests
{
    private static PdndRequestContext Context(params PdndRequestHeader[] headers) => new()
    {
        Method = "GET",
        Path = "/x",
        Headers = headers
    };

    [Fact]
    public void Extract_JoinsEveryXForwardedForValue_InArrivalOrder()
    {
        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("X-Forwarded-For", new[] { "1.1.1.1, 2.2.2.2", "3.3.3.3" })),
            new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.NetForwardedFor).Should().Be("1.1.1.1, 2.2.2.2, 3.3.3.3");
    }

    [Fact]
    public void Extract_JoinsForwardedValues_AcrossSeparateHeaderEntries()
    {
        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(
                new PdndRequestHeader("Forwarded", new[] { "for=1.1.1.1" }),
                new PdndRequestHeader("forwarded", new[] { "for=\"[2001:db8::1]\";proto=https" })),
            new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.NetForwardedFor).Should().Be("1.1.1.1, 2001:db8::1");
    }

    [Fact]
    public void Extract_DoesNotMutateTheCallersHeaderLists()
    {
        var first = new List<string> { "for=1.1.1.1" };
        var second = new List<string> { "for=2.2.2.2" };

        new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Headers = new[] { new PdndRequestHeader("Forwarded", first), new PdndRequestHeader("forwarded", second) }
        }, new PdndMetadataOptions());

        first.Should().Equal("for=1.1.1.1");
        second.Should().Equal("for=2.2.2.2");
    }

    [Theory]
    [InlineData("For=1.1.1.1;Proto=https", "1.1.1.1")]
    [InlineData("proto=https; for=1.1.1.1 , for=2.2.2.2", "1.1.1.1, 2.2.2.2")]
    [InlineData("for=\"[2001:db8::1]:4711\"", "2001:db8::1")]
    [InlineData("for=, for=2.2.2.2", "2.2.2.2")]
    public void Forwarded_ToleratesCaseSpacingAndEmptyElements(string header, string expected)
    {
        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("Forwarded", new[] { header })), new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.NetForwardedFor).Should().Be(expected);
    }

    [Fact]
    public void XForwardedFor_SkipsEmptyElements()
    {
        var md = new DefaultPdndMetadataExtractor().Extract(
            Context(new PdndRequestHeader("X-Forwarded-For", new[] { "1.1.1.1,, 2.2.2.2 ,", " " })), new PdndMetadataOptions());

        md.GetFirstValue(PdndMetadataKeys.NetForwardedFor).Should().Be("1.1.1.1, 2.2.2.2");
    }
}
