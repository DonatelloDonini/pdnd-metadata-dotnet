// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Text.Json;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Extraction.Pdnd;

/// <summary>
/// Extracts best-effort fields from PDND Tracking Evidence (JWS/JWT-like token).
/// </summary>
public static class PdndTrackingEvidenceExtractor
{
    /// <summary>
    /// Extracts header fields (alg/kid/typ), registered claims, and the AUDIT_REST audit claims
    /// (userID, userLocation, LoA, purposeId, dnonce) if present.
    /// This method is fail-soft and never throws.
    /// </summary>
    /// <param name="metadata">Target metadata snapshot.</param>
    /// <param name="token">Decoded token parts.</param>
    public static void Extract(PdndCallerMetadata metadata, JwtParts token)
        => TokenClaims.Read(metadata, token, ReadHeader, ReadPayload);

    private static void ReadHeader(PdndCallerMetadata metadata, JsonElement header)
        => TokenClaims.AddJoseHeader(
            metadata, header, PdndMetadataKeys.PdndTrackingAlg, PdndMetadataKeys.PdndTrackingKid, PdndMetadataKeys.PdndTrackingTyp);

    private static void ReadPayload(PdndCallerMetadata metadata, JsonElement payload)
    {
        TokenClaims.Add(metadata, payload, "iss", PdndMetadataKeys.PdndTrackingIss);
        TokenClaims.Add(metadata, payload, "sub", PdndMetadataKeys.PdndTrackingSub);
        TokenClaims.Add(metadata, payload, "jti", PdndMetadataKeys.PdndTrackingJti);
        TokenClaims.AddAudience(metadata, payload, PdndMetadataKeys.PdndTrackingAud);
        TokenClaims.Add(metadata, payload, "iat", PdndMetadataKeys.PdndTrackingIat);
        TokenClaims.Add(metadata, payload, "nbf", PdndMetadataKeys.PdndTrackingNbf);
        TokenClaims.Add(metadata, payload, "exp", PdndMetadataKeys.PdndTrackingExp);

        // AUDIT_REST_01/02 audit claims. The set is agreed between fruitore and erogatore:
        // userID, userLocation and LoA are the ones the AgID guidelines suggest; purposeId and
        // dnonce appear in published examples.
        TokenClaims.Add(metadata, payload, "userID", PdndMetadataKeys.PdndTrackingUserId);
        TokenClaims.Add(metadata, payload, "userLocation", PdndMetadataKeys.PdndTrackingUserLocation);
        TokenClaims.Add(metadata, payload, "LoA", PdndMetadataKeys.PdndTrackingLoA);
        TokenClaims.Add(metadata, payload, "purposeId", PdndMetadataKeys.PdndTrackingPurposeId);
        TokenClaims.Add(metadata, payload, "dnonce", PdndMetadataKeys.PdndTrackingDnonce);
    }
}
