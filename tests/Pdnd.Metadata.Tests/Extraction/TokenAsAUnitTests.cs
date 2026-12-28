// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Extraction;

/// <summary>
/// The specification requires a token to be decoded as a unit: header claims alone would suggest
/// that a well-formed token arrived.
/// </summary>
public sealed class TokenAsAUnitTests
{
    public static TheoryData<string, string> UnreadableTokens => new()
    {
        { "{\"alg\":\"RS256\"}", "not json" },
        { "{\"alg\":\"RS256\"}", "{\"iss\":\"cut off" },
        { "{\"alg\":\"RS256\"}", "[\"iss\"]" },
        { "{\"alg\":\"RS256\"}", "null" },
        { "not json", "{\"iss\":\"x\"}" },
        { "[\"alg\"]", "{\"iss\":\"x\"}" }
    };

    [Theory]
    [MemberData(nameof(UnreadableTokens))]
    public void ATokenWithAnUnreadableSegment_ProducesNoKeyAtAll(string header, string payload)
    {
        var token = Base64UrlTestHelper.Jwt(header, payload, "sig");

        var md = new DefaultPdndMetadataExtractor().Extract(new PdndRequestContext
        {
            Method = "GET",
            Headers = new[]
            {
                new PdndRequestHeader("Authorization", new[] { "Bearer " + token }),
                new PdndRequestHeader("Agid-JWT-TrackingEvidence", new[] { token }),
                new PdndRequestHeader("DPoP", new[] { token }),
                new PdndRequestHeader("Agid-JWT-Signature", new[] { token })
            }
        }, new PdndMetadataOptions());

        md.Snapshot().Keys.Should().NotContain(key => key.StartsWith("pdnd."));
    }
}
