// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Text.Json;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Extraction.Pdnd;

/// <summary>
/// Extracts best-effort fields from the Agid-JWT-Signature header (JWS/JWT-like token).
/// Used in PDND flows for request signing (integrity).
/// </summary>
public static class PdndSignatureExtractor
{
    // Names whose signed value is a credential, withheld regardless of configuration. The
    // default extractor additionally applies PdndMetadataOptions.HeaderDenyList.
    private static readonly HashSet<string> CredentialHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization",
        "proxy-authorization",
        "cookie",
        "set-cookie"
    };

    private const int MaxSignedHeaderNameLength = 256;

    /// <summary>
    /// Extracts header fields (alg/kid/typ) and selected payload claims if present.
    /// This method is fail-soft and never throws.
    /// </summary>
    /// <param name="metadata">Target metadata snapshot.</param>
    /// <param name="token">Decoded token parts.</param>
    public static void Extract(PdndCallerMetadata metadata, JwtParts token)
        => TokenClaims.Read(metadata, token, ReadHeader, ReadPayload);

    private static void ReadHeader(PdndCallerMetadata metadata, JsonElement header)
        => TokenClaims.AddJoseHeader(
            metadata, header, PdndMetadataKeys.PdndSignatureAlg, PdndMetadataKeys.PdndSignatureKid, PdndMetadataKeys.PdndSignatureTyp);

    private static void ReadPayload(PdndCallerMetadata metadata, JsonElement payload)
    {
        TokenClaims.Add(metadata, payload, "iss", PdndMetadataKeys.PdndSignatureIss);
        TokenClaims.Add(metadata, payload, "sub", PdndMetadataKeys.PdndSignatureSub);
        TokenClaims.Add(metadata, payload, "jti", PdndMetadataKeys.PdndSignatureJti);
        TokenClaims.AddAudience(metadata, payload, PdndMetadataKeys.PdndSignatureAud);
        TokenClaims.Add(metadata, payload, "iat", PdndMetadataKeys.PdndSignatureIat);
        TokenClaims.Add(metadata, payload, "exp", PdndMetadataKeys.PdndSignatureExp);

        if (JwtJsonReader.TryReadSignedHeaders(payload, out var signedHeaders))
            AddSignedHeaders(metadata, signedHeaders);
    }

    private static void AddSignedHeaders(
        PdndCallerMetadata metadata, IReadOnlyList<KeyValuePair<string, string>> signedHeaders)
    {
        // Every name is listed, including those whose value is withheld below.
        metadata.Add(
            PdndMetadataKeys.PdndSignatureSignedHeaders,
            string.Join(", ", signedHeaders.Select(header => header.Key)),
            PdndMetadataSource.Claims);

        foreach (var (name, value) in signedHeaders)
        {
            if (value.Length > 0 && CanStoreValueOf(name))
                metadata.Add(PdndMetadataKeys.PdndSignatureSignedHeaderPrefix + name, value, PdndMetadataSource.Claims);
        }
    }

    /// <summary>
    /// Whether the value of a signed header may be stored under a key made from its name.
    /// </summary>
    /// <remarks>
    /// A client may sign its Authorization header, whose value is then the voucher itself and
    /// must never be stored. A name that is not a header token (zero-width or other invisible
    /// characters included) was never on the wire and could disguise such a header; an overlong
    /// one would only make an unbounded key.
    /// </remarks>
    private static bool CanStoreValueOf(string name)
        => !CredentialHeaders.Contains(name)
           && name.Length <= MaxSignedHeaderNameLength
           && IsHeaderNameToken(name);

    /// <summary>RFC 9110 §5.6.2: a header name is a non-empty sequence of tchar.</summary>
    private static bool IsHeaderNameToken(string name)
    {
        foreach (var c in name)
        {
            var isTchar = c is >= 'a' and <= 'z'
                or >= 'A' and <= 'Z'
                or >= '0' and <= '9'
                or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.'
                or '^' or '_' or '`' or '|' or '~';

            if (!isTchar)
                return false;
        }

        return name.Length > 0;
    }
}
