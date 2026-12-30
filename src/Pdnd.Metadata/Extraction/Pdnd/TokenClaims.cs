// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using System.Text.Json;
using Pdnd.Metadata.Extraction.Jwt;
using Pdnd.Metadata.Models;

namespace Pdnd.Metadata.Extraction.Pdnd;

/// <summary>
/// The part every token extractor shares: parsing the two JSON documents fail-soft, and copying
/// claims into the snapshot under their canonical keys.
/// </summary>
internal static class TokenClaims
{
    /// <summary>
    /// Parses the JOSE header and the payload, then passes each root element to its reader.
    /// Never throws. A token is read as a unit: unless both parts are JSON objects nothing is
    /// added, because header claims alone would suggest that a well-formed token arrived.
    /// </summary>
    internal static void Read(
        PdndCallerMetadata metadata,
        JwtParts token,
        Action<PdndCallerMetadata, JsonElement> readHeader,
        Action<PdndCallerMetadata, JsonElement> readPayload)
    {
        try
        {
            using var header = JsonDocument.Parse(UnpairedSurrogates.Blank(token.HeaderJson));
            using var payload = JsonDocument.Parse(UnpairedSurrogates.Blank(token.PayloadJson));

            if (header.RootElement.ValueKind != JsonValueKind.Object ||
                payload.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            readHeader(metadata, header.RootElement);
            readPayload(metadata, payload.RootElement);
        }
        catch
        {
            // Fail-soft: an unreadable token must not break the request.
        }
    }

    /// <summary>Copies the JOSE header fields every PDND token carries.</summary>
    internal static void AddJoseHeader(
        PdndCallerMetadata metadata, JsonElement header, string algKey, string kidKey, string typKey)
    {
        Add(metadata, header, "alg", algKey, PdndMetadataSource.Header);
        Add(metadata, header, "kid", kidKey, PdndMetadataSource.Header);
        Add(metadata, header, "typ", typKey, PdndMetadataSource.Header);
    }

    /// <summary>Copies a scalar payload claim, if present.</summary>
    internal static void Add(PdndCallerMetadata metadata, JsonElement payload, string claim, string key)
        => Add(metadata, payload, claim, key, PdndMetadataSource.Claims);

    /// <summary>Copies the "aud" claim, joining an array into one comma-separated value.</summary>
    internal static void AddAudience(PdndCallerMetadata metadata, JsonElement payload, string key)
    {
        if (JwtJsonReader.TryReadAudience(payload, out var audience))
            metadata.Add(key, audience, PdndMetadataSource.Claims);
    }

    /// <summary>Gets a claim whose value is a JSON object, such as "cnf" or "digest".</summary>
    internal static bool TryGetObject(JsonElement payload, string claim, out JsonElement value)
    {
        value = default;

        return payload.ValueKind == JsonValueKind.Object
               && payload.TryGetProperty(claim, out value)
               && value.ValueKind == JsonValueKind.Object;
    }

    private static void Add(
        PdndCallerMetadata metadata, JsonElement root, string name, string key, PdndMetadataSource source)
    {
        if (JwtJsonReader.TryReadString(root, name, out var value))
            metadata.Add(key, value, source);
    }
}
