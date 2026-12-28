// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Text.Json;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Extraction.Pdnd;

/// <summary>
/// Extracts best-effort fields from the DPoP proof header (JWS/JWT-like token).
/// </summary>
public static class PdndDpopExtractor
{
    /// <summary>
    /// Extracts header fields (alg/kid/typ) and the proof claims (htm/htu/jti/iat/exp/ath/nonce)
    /// if present.
    /// This method is fail-soft and never throws.
    /// </summary>
    /// <param name="metadata">Target metadata snapshot.</param>
    /// <param name="token">Decoded DPoP proof parts.</param>
    public static void Extract(PdndCallerMetadata metadata, JwtParts token)
        => TokenClaims.Read(metadata, token, ReadHeader, ReadPayload);

    private static void ReadHeader(PdndCallerMetadata metadata, JsonElement header)
        => TokenClaims.AddJoseHeader(
            metadata, header, PdndMetadataKeys.PdndDpopAlg, PdndMetadataKeys.PdndDpopKid, PdndMetadataKeys.PdndDpopTyp);

    private static void ReadPayload(PdndCallerMetadata metadata, JsonElement payload)
    {
        TokenClaims.Add(metadata, payload, "htm", PdndMetadataKeys.PdndDpopHtm);
        TokenClaims.Add(metadata, payload, "htu", PdndMetadataKeys.PdndDpopHtu);
        TokenClaims.Add(metadata, payload, "jti", PdndMetadataKeys.PdndDpopJti);
        TokenClaims.Add(metadata, payload, "iat", PdndMetadataKeys.PdndDpopIat);
        TokenClaims.Add(metadata, payload, "exp", PdndMetadataKeys.PdndDpopExp);
        TokenClaims.Add(metadata, payload, "ath", PdndMetadataKeys.PdndDpopAth);
        TokenClaims.Add(metadata, payload, "nonce", PdndMetadataKeys.PdndDpopNonce);
    }
}
