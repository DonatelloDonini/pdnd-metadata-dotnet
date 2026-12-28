// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Text.Json;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Extraction.Pdnd;

/// <summary>
/// Extracts PDND voucher-related fields from a decoded JWT (best-effort, no validation).
/// </summary>
public static class PdndVoucherClaimsExtractor
{
    /// <summary>
    /// Extracts known voucher fields and stores them into metadata using canonical PDND keys.
    /// This method is fail-soft and never throws.
    /// </summary>
    /// <param name="metadata">Target metadata snapshot.</param>
    /// <param name="jwt">Decoded JWT parts.</param>
    public static void Extract(PdndCallerMetadata metadata, JwtParts jwt)
        => TokenClaims.Read(metadata, jwt, ReadHeader, ReadPayload);

    private static void ReadHeader(PdndCallerMetadata metadata, JsonElement header)
        => TokenClaims.AddJoseHeader(
            metadata, header, PdndMetadataKeys.PdndVoucherAlg, PdndMetadataKeys.PdndVoucherKid, PdndMetadataKeys.PdndVoucherTyp);

    private static void ReadPayload(PdndCallerMetadata metadata, JsonElement payload)
    {
        TokenClaims.Add(metadata, payload, "iss", PdndMetadataKeys.PdndVoucherIss);
        TokenClaims.Add(metadata, payload, "sub", PdndMetadataKeys.PdndVoucherSub);
        TokenClaims.AddAudience(metadata, payload, PdndMetadataKeys.PdndVoucherAud);
        TokenClaims.Add(metadata, payload, "jti", PdndMetadataKeys.PdndVoucherJti);
        TokenClaims.Add(metadata, payload, "iat", PdndMetadataKeys.PdndVoucherIat);
        TokenClaims.Add(metadata, payload, "nbf", PdndMetadataKeys.PdndVoucherNbf);
        TokenClaims.Add(metadata, payload, "exp", PdndMetadataKeys.PdndVoucherExp);

        TokenClaims.Add(metadata, payload, "purposeId", PdndMetadataKeys.PdndVoucherPurposeId);
        TokenClaims.Add(metadata, payload, "clientId", PdndMetadataKeys.PdndVoucherClientId);
        TokenClaims.Add(metadata, payload, "client_id", PdndMetadataKeys.PdndVoucherClientIdUnderscore);
        TokenClaims.Add(metadata, payload, "organizationId", PdndMetadataKeys.PdndVoucherOrganizationId);
        TokenClaims.Add(metadata, payload, "dnonce", PdndMetadataKeys.PdndVoucherDnonce);

        // Identity of the parties and of the e-service version, as issued by PDND.
        TokenClaims.Add(metadata, payload, "consumerId", PdndMetadataKeys.PdndVoucherConsumerId);
        TokenClaims.Add(metadata, payload, "producerId", PdndMetadataKeys.PdndVoucherProducerId);
        TokenClaims.Add(metadata, payload, "eserviceId", PdndMetadataKeys.PdndVoucherEserviceId);
        TokenClaims.Add(metadata, payload, "descriptorId", PdndMetadataKeys.PdndVoucherDescriptorId);

        // Asynchronous exchanges only: the interaction, its phase, and the callback endpoint.
        TokenClaims.Add(metadata, payload, "interactionId", PdndMetadataKeys.PdndVoucherInteractionId);
        TokenClaims.Add(metadata, payload, "scope", PdndMetadataKeys.PdndVoucherScope);
        TokenClaims.Add(metadata, payload, "urlCallback", PdndMetadataKeys.PdndVoucherUrlCallback);

        // DPoP-bound vouchers carry the thumbprint of the bound key (RFC 9449 §6.1).
        if (TokenClaims.TryGetObject(payload, "cnf", out var confirmation))
            TokenClaims.Add(metadata, confirmation, "jkt", PdndMetadataKeys.PdndVoucherCnfJkt);

        // AUDIT_REST_02: hash of the tracking evidence sent along with the voucher.
        if (TokenClaims.TryGetObject(payload, "digest", out var digest))
        {
            TokenClaims.Add(metadata, digest, "alg", PdndMetadataKeys.PdndVoucherDigestAlg);
            TokenClaims.Add(metadata, digest, "value", PdndMetadataKeys.PdndVoucherDigestValue);
        }
    }
}
