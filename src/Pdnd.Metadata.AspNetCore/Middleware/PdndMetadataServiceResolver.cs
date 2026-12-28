// (c) 2026 Francesco Del Re <francesco.delre.87@gmail.com>
// This code is licensed under MIT license (see LICENSE for details)
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pdnd.Metadata.Extraction;
using Pdnd.Metadata.Options;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Pdnd.Metadata.AspNetCore.Middleware;

/// <summary>
/// Resolves the services the middleware needs from the current request, without ever throwing.
/// </summary>
internal sealed class PdndMetadataServiceResolver
{
    private readonly IPdndMetadataExtractor _defaultExtractor = new DefaultPdndMetadataExtractor();
    private readonly IOptions<PdndMetadataOptions> _defaultOptions = MsOptions.Create(new PdndMetadataOptions());
    private readonly ThrottledWarning _notRegistered;
    private readonly ThrottledWarning _resolutionFailed;

    internal PdndMetadataServiceResolver(ILogger? logger)
    {
        _notRegistered = new ThrottledWarning(logger,
            "UsePdndMetadata() found no IPdndMetadataExtractor; call services.AddPdndMetadata(). " +
            "Extraction runs with the default extractor.");
        _resolutionFailed = new ThrottledWarning(logger,
            "Failed to resolve the PDND metadata services. Continuing with empty metadata.");
    }

    /// <summary>
    /// Resolves the extractor and the options, using the defaults for a service that is not
    /// registered.
    /// </summary>
    /// <returns>
    /// <c>false</c> when a registered service fails to resolve. The defaults are not used then:
    /// they would ignore the configured exclusions and capture restrictions.
    /// </returns>
    internal bool TryResolve(
        HttpContext context, out IPdndMetadataExtractor extractor, out IOptions<PdndMetadataOptions> options)
    {
        extractor = _defaultExtractor;
        options = _defaultOptions;

        try
        {
            if (context.RequestServices?.GetService<IPdndMetadataExtractor>() is { } registered)
                extractor = registered;
            else
                _notRegistered.Report();

            // Absent only when no options infrastructure is registered at all, in which case
            // nothing could have configured them and the defaults are faithful.
            options = context.RequestServices?.GetService<IOptions<PdndMetadataOptions>>() ?? _defaultOptions;
            return true;
        }
        catch (Exception ex)
        {
            _resolutionFailed.Report(ex);
            return false;
        }
    }
}
