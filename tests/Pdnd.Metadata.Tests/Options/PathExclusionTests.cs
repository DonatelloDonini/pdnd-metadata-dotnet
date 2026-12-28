// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Options;

namespace Pdnd.Metadata.Tests.Options;

/// <summary>
/// <see cref="PdndMetadataOptions.PathExclusions"/> matches whole path segments.
/// </summary>
public sealed class PathExclusionTests
{
    [Theory]
    [InlineData("/health", "/health", true)]
    [InlineData("/health", "/HEALTH", true)]
    [InlineData("/health", "/health/ready", true)]
    [InlineData("/health/", "/health", true)]
    [InlineData("/health/", "/health/live", true)]
    [InlineData("/health", "/healthcare", false)]
    [InlineData("/health", "/health-records", false)]
    [InlineData("/health", "/api/health", false)]
    [InlineData("/", "/anything", true)]
    public void IsPathExcluded_MatchesWholeSegments(string exclusion, string path, bool expected)
    {
        var options = new PdndMetadataOptions();
        options.PathExclusions.Add(exclusion);

        options.IsPathExcluded(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("//", "/api/resource", false)]
    [InlineData("//", "//double", true)]
    [InlineData("///", "/api/resource", false)]
    [InlineData("/", "/api/resource", true)]
    public void IsPathExcluded_SlashOnlyPrefixes_MatchLiterally(string exclusion, string path, bool expected)
    {
        // "//" collapsed to the root would silently exclude every request.
        var options = new PdndMetadataOptions();
        options.PathExclusions.Add(exclusion);

        options.IsPathExcluded(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void IsPathExcluded_IgnoresEmptyEntries_RatherThanExcludingEverything(string? exclusion)
    {
        var options = new PdndMetadataOptions();
        options.PathExclusions.Add(exclusion!);

        options.IsPathExcluded("/api/resource").Should().BeFalse();
    }
}
