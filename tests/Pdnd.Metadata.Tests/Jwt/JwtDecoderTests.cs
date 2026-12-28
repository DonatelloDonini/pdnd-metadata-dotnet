// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using AwesomeAssertions;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Tests.TestHelpers;

namespace Pdnd.Metadata.Tests.Jwt;

public class JwtDecoderTests
{
    [Fact]
    public void TryDecode_ShouldReturnFalse_WhenTokenIsNullOrWhitespace()
    {
        JwtDecoder.TryDecode(null!, out _).Should().BeFalse();
        JwtDecoder.TryDecode("", out _).Should().BeFalse();
        JwtDecoder.TryDecode("   ", out _).Should().BeFalse();
    }

    [Fact]
    public void TryDecode_ShouldReturnFalse_WhenLessThanTwoSegments()
    {
        JwtDecoder.TryDecode("abc", out _).Should().BeFalse();
        JwtDecoder.TryDecode("a.b", out _).Should().BeFalse(); // not valid base64url -> decode fails
    }

    [Fact]
    public void TryDecode_ShouldDecodeHeaderAndPayload_WhenTwoSegments_WithoutSignature()
    {
        var token = Base64UrlTestHelper.Jwt(
            headerJson: "{\"alg\":\"none\"}",
            payloadJson: "{\"iss\":\"x\"}");

        JwtDecoder.TryDecode(token, out var parts).Should().BeTrue();
        parts!.HeaderJson.Should().Contain("\"alg\"");
        parts.PayloadJson.Should().Contain("\"iss\"");
        parts.SignatureBase64Url.Should().BeNull();
    }

    [Fact]
    public void TryDecode_ShouldKeepSignature_WhenThreeSegments()
    {
        var token = Base64UrlTestHelper.Jwt(
            headerJson: "{\"alg\":\"RS256\"}",
            payloadJson: "{\"sub\":\"y\"}",
            signature: "sigPart");

        JwtDecoder.TryDecode(token, out var parts).Should().BeTrue();
        parts!.SignatureBase64Url.Should().Be("sigPart");
    }

    [Fact]
    public void TryDecode_ShouldDecodeHeaderAndUseEmptyPayload_WhenTokenIsJweWithFiveSegments()
    {
        var header = Base64UrlTestHelper.EncodeUtf8("{\"alg\":\"dir\",\"kid\":\"k1\",\"typ\":\"JWT\"}");

        // JWE compact: protected-header.encrypted-key.iv.ciphertext.tag
        // For alg=dir encrypted-key can be empty.
        var token = $"{header}..iv.ciphertext.tag";

        JwtDecoder.TryDecode(token, out var parts).Should().BeTrue();
        parts!.HeaderJson.Should().Contain("\"alg\":\"dir\"");
        parts.PayloadJson.Should().Be("{}");
        parts.SignatureBase64Url.Should().BeNull();
    }

    [Fact]
    public void TryDecode_ShouldReturnFalse_WhenTokenIsJweAndRequiredSegmentsAreMissing()
    {
        var header = Base64UrlTestHelper.EncodeUtf8("{\"alg\":\"dir\"}");

        // Missing ciphertext segment.
        var token = $"{header}..iv..tag";

        JwtDecoder.TryDecode(token, out _).Should().BeFalse();
    }

    [Fact]
    public void TryDecode_ShouldReturnFalse_WhenTokenIsJweAndHeaderIsNotBase64UrlJson()
    {
        // Invalid protected header segment.
        var token = "@@invalid@@..iv.ciphertext.tag";

        JwtDecoder.TryDecode(token, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".abc.")]
    [InlineData("abc..def")]
    public void TryDecode_ShouldReturnFalse_ForClearlyMalformedToken(string token)
    {
        JwtDecoder.TryDecode(token, out _).Should().BeFalse();
    }

    [Fact]
    public void TryDecode_ShouldReturnFalse_WhenSegmentsBetweenDotsAreEmpty()
    {
        // "header..payload" has an empty second segment — invalid JWT structure
        var header = Base64UrlTestHelper.EncodeUtf8("{\"alg\":\"none\"}");
        var payload = Base64UrlTestHelper.EncodeUtf8("{\"iss\":\"x\"}");
        var token = $"{header}..{payload}";

        JwtDecoder.TryDecode(token, out _).Should().BeFalse();
    }

    [Fact]
    public void TryDecode_DecodesTokensLargerThanTheStackBuffer()
    {
        // A payload well above 1024 characters takes the pooled-buffer path.
        var big = new string('x', 5000);
        var token = Base64UrlTestHelper.Jwt("{\"alg\":\"RS256\"}", "{\"jti\":\"" + big + "\"}", "sig");

        JwtDecoder.TryDecode(token, out var parts).Should().BeTrue();
        parts!.PayloadJson.Should().Contain(big);
    }

    [Theory]
    [InlineData("e30.e30xx")]       // payload length 4n+1 cannot be Base64
    [InlineData("e30.eyJpc3MiOiJhYj4+Pj4ifQ")]    // valid JSON, but "+" is standard Base64
    [InlineData("e30.eyJpc3MiOiJhYj8/Pz8ifQ")]    // valid JSON, but "/" is standard Base64
    [InlineData("e30.eyJpc3Mi OiJhIn0")]          // valid JSON, but Convert would skip the space
    [InlineData("e30.eyJpc3MiOiJhIn0=")]          // valid JSON, but Base64Url has no padding here
    [InlineData("e30.wyg")]         // decodes to 0xC3 0x28: invalid UTF-8
    public void TryDecode_RejectsMalformedSegments(string token)
    {
        JwtDecoder.TryDecode(token, out var parts).Should().BeFalse();
        parts.Should().BeNull();
    }

    [Fact]
    public void TryDecode_RejectsFourSegments_EvenWhenEachOneDecodes()
    {
        JwtDecoder.TryDecode("e30.e30.e30.e30", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("e30..iv.text.tag", true)]     // no encrypted key, as with "dir"
    [InlineData("e30.key..text.tag", false)]
    [InlineData("e30.key.iv..tag", false)]
    [InlineData("e30.key.iv.text.", false)]
    public void TryDecode_RequiresEveryJweSegmentExceptTheEncryptedKey(string token, bool expected)
    {
        JwtDecoder.TryDecode(token, out _).Should().Be(expected);
    }

    [Fact]
    public void TryDecode_IgnoresWhitespaceAroundTheToken()
    {
        JwtDecoder.TryDecode(" e30.e30.sig\t", out var parts).Should().BeTrue();
        parts!.SignatureBase64Url.Should().Be("sig");
    }

    [Fact]
    public void TryDecode_RestoresPayloadsOfEveryLength_AcrossTheBufferBoundaries()
    {
        // The characters exercise the whole alphabet, including '-' and '_', and the lengths cross
        // the points where the decoder moves from the stack to pooled buffers.
        const string sample = "a~>?\u00e0\u20ac\U0001F600";
        var text = string.Concat(Enumerable.Repeat(sample, 120));

        for (var length = 1; length <= text.Length; length++)
        {
            if (char.IsHighSurrogate(text[length - 1]))
                continue;

            var payload = text.Substring(0, length);

            JwtDecoder.TryDecode("e30." + Base64UrlTestHelper.EncodeUtf8(payload), out var parts).Should().BeTrue();
            parts!.PayloadJson.Should().Be(payload);
        }
    }
}
