// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction.Pdnd;

namespace Pdnd.Metadata.Tests.Pdnd;

public class PdndAuthorizationTests
{
    [Fact]
    public void TryGetBearerToken_ShouldExtractToken_CaseInsensitive()
    {
        PdndAuthorization.TryGetBearerToken("Bearer abc", out var token).Should().BeTrue();
        token.Should().Be("abc");

        PdndAuthorization.TryGetBearerToken("bearer xyz", out token).Should().BeTrue();
        token.Should().Be("xyz");
    }

    [Fact]
    public void TryGetBearerToken_ShouldTrimToken()
    {
        PdndAuthorization.TryGetBearerToken("Bearer   abc   ", out var token).Should().BeTrue();
        token.Should().Be("abc");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic abc")]
    [InlineData("Bearer")]
    [InlineData("Bearer   ")]
    public void TryGetBearerToken_ShouldReturnFalse_WhenInvalid(string? header)
    {
        PdndAuthorization.TryGetBearerToken(header, out _).Should().BeFalse();
    }

    [Fact]
    public void TryGetBearerToken_RejectsTheDpopScheme()
    {
        PdndAuthorization.TryGetBearerToken("DPoP abc", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(" Bearer abc")]
    [InlineData("\tBearer abc")]
    public void TryGetBearerToken_RejectsLeadingWhitespace(string header)
    {
        PdndAuthorization.TryGetBearerToken(header, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("DPoP abc", "abc")]
    [InlineData("dpop   abc  ", "abc")]
    [InlineData("Bearer abc", "abc")]
    public void TryGetVoucherToken_AcceptsBearerAndDpopSchemes(string header, string expected)
    {
        PdndAuthorization.TryGetVoucherToken(header, out var token).Should().BeTrue();
        token.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Basic abc")]
    [InlineData("DPoP")]
    [InlineData("DPoP   ")]
    [InlineData("DPoPabc")]
    [InlineData("Bearerabc")]
    public void TryGetVoucherToken_RejectsOtherSchemes(string? header)
    {
        PdndAuthorization.TryGetVoucherToken(header, out _).Should().BeFalse();
    }
}
