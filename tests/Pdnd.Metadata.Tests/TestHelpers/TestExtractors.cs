// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Models;
using Pdnd.Metadata.Options;
using Pdnd.Metadata.RequestContext;

namespace Pdnd.Metadata.Tests.TestHelpers;

/// <summary>An extractor that breaks the contract by throwing.</summary>
internal sealed class ThrowingExtractor : IPdndMetadataExtractor
{
    public PdndCallerMetadata Extract(PdndRequestContext context, PdndMetadataOptions options)
        => throw new InvalidOperationException("boom");
}

/// <summary>A custom extractor, told apart from the default one by its empty result.</summary>
internal sealed class EmptyExtractor : IPdndMetadataExtractor
{
    public PdndCallerMetadata Extract(PdndRequestContext context, PdndMetadataOptions options) => new();
}
